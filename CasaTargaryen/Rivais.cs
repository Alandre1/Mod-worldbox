using System;
using System.Linq;
using System.Reflection;
using HarmonyLib;
using UnityEngine;

namespace CasaTargaryen
{
    /// <summary>
    /// Rivais da Casa Targaryen: os reinos vizinhos temem e invejam os dragões.
    /// De tempos em tempos (no tempo do mundo), se a Casa estiver com poucas guerras, um vizinho forte o bastante
    /// declara guerra contra ela usando a guerra do próprio jogo (com aviso, alianças e tudo).
    /// Antes quase ninguém atacava os Targaryen.
    /// </summary>
    public static class Rivais
    {
        public static bool ATIVO = true;
        public static float INTERVALO = 180f;     // tempo do mundo entre uma verificação e outra
        public static int MAX_GUERRAS = 2;        // com tantas guerras ou mais, ninguém novo declara
        public static float CHANCE = 0.5f;        // chance de alguém declarar a cada verificação
        public static float FORCA_MINIMA = 0.5f;  // o rival precisa ter pelo menos metade da força da Casa

        static float _proximo;

        static readonly MethodInfo mStartWar = AccessTools.Method(typeof(DiplomacyManager), "startWar",
            new[] { typeof(Kingdom), typeof(Kingdom), typeof(WarTypeAsset), typeof(bool) });
        static readonly FieldInfo fGuerraNormal = AccessTools.Field(typeof(WarTypeLibrary), "normal");

        public static void Zerar() { _proximo = 0f; }

        public static void Verificar(System.Collections.Generic.List<Kingdom> reinos)
        {
            if (!ATIVO || Tempo.Agora < _proximo) return;
            // diplomacia desligada nas leis do mundo: ninguém declara guerra (antes o mod declarava mesmo assim)
            try { if (!WorldLawLibrary.world_law_diplomacy.isEnabled()) return; } catch { }
            if (_proximo <= 0f) { _proximo = Tempo.Agora + INTERVALO; return; } // espera um pouco depois de abrir o mundo
            _proximo = Tempo.Agora + INTERVALO;
            foreach (Kingdom t in reinos)
            {
                try
                {
                    if (!Danca.EhCasaTargaryen(t) || t.cities.Count == 0) continue;
                    int guerras = 0;
                    try { guerras = t.getWars(false).Count(); } catch { }
                    if (guerras >= MAX_GUERRAS || UnityEngine.Random.value > CHANCE) continue;
                    Kingdom rival = Escolher(t, reinos);
                    if (rival != null) Declarar(rival, t);
                }
                catch (Exception e) { ModClass.Erro("Rivais: " + e.Message); }
            }
        }

        /// <summary>O vizinho mais perto (na mesma ilha), forte o bastante, que não é aliado nem já está em guerra.</summary>
        static Kingdom Escolher(Kingdom t, System.Collections.Generic.List<Kingdom> reinos)
        {
            float forcaCasa = Mathf.Max(1f, Estrategia.Forca(t));
            Kingdom melhor = null;
            int melhorD2 = int.MaxValue;
            Alliance aliancaCasa = null;
            try { aliancaCasa = t.getAlliance(); } catch { }
            foreach (Kingdom o in reinos)
            {
                if (o == t || o.cities.Count == 0 || Danca.EhCasaTargaryen(o)) continue;
                bool emGuerra;
                try { emGuerra = t.isInWarWith(o); } catch { emGuerra = true; }
                if (emGuerra) continue;
                try { if (aliancaCasa != null && o.getAlliance() == aliancaCasa) continue; } catch { }
                if (Estrategia.Forca(o) / forcaCasa < FORCA_MINIMA) continue;
                int d2 = DistanciaMesmaIlha(t, o);
                if (d2 < melhorD2) { melhorD2 = d2; melhor = o; }
            }
            return melhor;
        }

        static int DistanciaMesmaIlha(Kingdom a, Kingdom b)
        {
            int melhor = int.MaxValue;
            foreach (City ca in a.cities)
            {
                WorldTile ta = ca?.getTile(false);
                if (ta == null) continue;
                foreach (City cb in b.cities)
                {
                    WorldTile tb = cb?.getTile(false);
                    if (tb == null || !ta.isSameIsland(tb)) continue;
                    int dx = ta.x - tb.x, dy = ta.y - tb.y;
                    melhor = Math.Min(melhor, dx * dx + dy * dy);
                }
            }
            return melhor;
        }

        static void Declarar(Kingdom rival, Kingdom casa)
        {
            WarTypeAsset tipo = fGuerraNormal?.GetValue(null) as WarTypeAsset;
            if (tipo == null) return;
            War guerra = null;
            try { guerra = mStartWar?.Invoke(World.world.diplomacy, new object[] { rival, casa, tipo, true }) as War; } catch { }
            if (guerra == null)
                try { guerra = World.world.wars.newWar(rival, casa, tipo); } catch { }
            if (guerra != null)
                ModClass.Aviso(rival.name + " teme o poder dos dragões e declara guerra a " + casa.name + "!");
        }
    }
}
