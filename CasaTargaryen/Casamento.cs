using System;
using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using UnityEngine;

namespace CasaTargaryen
{
    /// <summary>
    /// Casamentos para manter o sangue:
    /// - os Targaryen legítimos solteiros casam entre si (primos, irmãos, tios: como nos livros);
    ///   primeiro dentro da mesma casa, depois com outra casa Targaryen que não esteja em guerra;
    /// - um Targaryen só casa com alguém de fora quando não há nenhum Targaryen solteiro disponível no reino;
    /// - filho de Targaryen com alguém de fora pode nascer sem o sangue (chance_sangue_misto no config).
    /// </summary>
    public static class Casamento
    {
        // chance de o filho de casamento misto herdar o sangue. 1 = sempre herda (só os dragões têm limite;
        // filhos e sobrenomes não, para a casa nunca ficar sem herdeiro para o trono)
        public static float CHANCE_SANGUE_MISTO = 1f;
        public static bool ATIVO = true;
        const float INTERVALO = 10f;

        static float _proximo;
        // reino -> Targaryen legítimos adultos e solteiros (para recusar casamento com gente de fora)
        static readonly Dictionary<long, List<Actor>> _solteiros = new Dictionary<long, List<Actor>>();

        /// <summary>Troca de mundo: esquece os solteiros do mundo velho.</summary>
        public static void Zerar() { _solteiros.Clear(); _proximo = 0f; }

        public static bool Legitimo(Actor a) =>
            a != null && a.isAlive() && a.hasTrait(ModClass.TRAIT_ID) && Linhagem.EhLegitimo(a);

        static bool Solteiro(Actor a) => !a.hasLover();

        public static bool Parentes(Actor a, Actor b)
        {
            // pai/mãe e filho não casam; irmãos, primos e tios podem (tradição Targaryen)
            try { return a.isParentOf(b) || b.isParentOf(a); } catch { return false; }
        }

        public static void Atualizar()
        {
            if (!ATIVO || Tempo.Agora < _proximo) return;
            _proximo = Tempo.Agora + INTERVALO; // tempo do mundo

            // todos os Targaryen legítimos adultos e solteiros, por reino
            var porReino = new Dictionary<long, List<Actor>>();
            _solteiros.Clear();
            foreach (Kingdom k in World.world.kingdoms.list)
            {
                if (k == null || !k.isAlive() || !k.isCiv()) continue;
                foreach (Actor a in k.getUnits())
                {
                    if (!Legitimo(a) || !a.isAdult() || !Solteiro(a)) continue;
                    if (!porReino.TryGetValue(k.getID(), out var l)) porReino[k.getID()] = l = new List<Actor>();
                    l.Add(a);
                }
            }
            foreach (var par in porReino) _solteiros[par.Key] = par.Value; // mesma lista, guardada para o Recusar
            if (porReino.Count == 0) return;

            int casamentos = 0;
            foreach (var par in porReino)
            {
                foreach (Actor a in par.Value)
                {
                    if (casamentos >= 3) return; // poucos por vez
                    if (a.hasLover()) continue;
                    Actor b = MelhorPar(a, par.Value) ?? ParDeOutraCasa(a, porReino);
                    if (b == null) continue;
                    Casar(a, b);
                    casamentos++;
                }
            }
        }

        static Actor MelhorPar(Actor a, List<Actor> lista)
        {
            bool mulher = Interno.EhMulher(a);
            Actor melhor = null;
            int melhorDif = int.MaxValue;
            foreach (Actor b in lista)
            {
                if (b == a || b.hasLover() || Interno.EhMulher(b) == mulher || Parentes(a, b)) continue;
                int dif = Math.Abs(a.getAge() - b.getAge());
                if (dif < melhorDif) { melhorDif = dif; melhor = b; }
            }
            return melhor;
        }

        static Actor ParDeOutraCasa(Actor a, Dictionary<long, List<Actor>> porReino)
        {
            if (a.kingdom == null) return null;
            foreach (var par in porReino)
            {
                if (par.Key == a.kingdom.getID()) continue;
                Kingdom outro = par.Value.Count > 0 ? par.Value[0].kingdom : null;
                if (outro == null) continue;
                bool guerra;
                try { guerra = a.kingdom.isInWarWith(outro); } catch { guerra = true; }
                if (guerra) continue;
                Actor b = MelhorPar(a, par.Value);
                if (b != null) return b;
            }
            return null;
        }

        static void Casar(Actor a, Actor b)
        {
            try
            {
                // casamento entre casas: quem não é rei vai morar no reino do outro
                if (a.kingdom != b.kingdom)
                {
                    Actor muda = b.isKing() ? a : b, fica = muda == a ? b : a;
                    if (fica.city != null) muda.joinCity(fica.city);
                }
                a.becomeLoversWith(b);
                if (a.current_tile != null && b.current_tile != null) b.moveTo(a.current_tile);
                string onde = a.kingdom != null ? " (" + a.kingdom.name + ")" : "";
                ModClass.Aviso("Casamento real: " + a.getName() + " e " + b.getName() + onde + "!");
            }
            catch (Exception e) { ModClass.Erro("Erro no casamento: " + e.Message); }
        }

        /// <summary>Recusar casamento de um Targaryen legítimo com alguém de fora, se há Targaryen solteiro do sexo certo no reino.</summary>
        public static bool Recusar(Actor a, Actor b)
        {
            if (!ATIVO || a == null || b == null) return false;
            bool ta = Legitimo(a), tb = Legitimo(b);
            if (ta == tb) return false;               // os dois Targaryen, ou nenhum: tudo bem
            Actor targ = ta ? a : b, fora = ta ? b : a;
            if (targ.kingdom == null || !_solteiros.TryGetValue(targ.kingdom.getID(), out var s)) return false;
            bool mulher = Interno.EhMulher(targ);
            // só recusa se existe um Targaryen que serviria DE VERDADE: solteiro, do outro sexo e que não seja pai/mãe/filho.
            // Antes contava pai e filho também, e um rei viúvo com só uma filha solteira nunca mais casava.
            foreach (Actor c in s)
            {
                if (c == targ || c == null || !c.isAlive() || c.hasLover()) continue;
                if (Interno.EhMulher(c) == mulher || Parentes(targ, c)) continue;
                return true; // existe Targaryen solteiro que serviria: casamento com gente de fora recusado
            }
            return false;
        }

        /// <summary>Filho recém-nascido de Targaryen com alguém de fora: pode nascer sem o sangue.</summary>
        public static bool PerdeuOSangue(Actor filho, List<Actor> pais)
        {
            if (filho.getAge() > 1 || pais.Count < 2) return false;
            int comSangue = pais.Count(p => p.hasTrait(ModClass.TRAIT_ID));
            if (comSangue != 1) return false;
            if (UnityEngine.Random.value < CHANCE_SANGUE_MISTO) return false;
            filho.removeTrait(ModClass.TRAIT_ID);
            ModClass.Info(filho.getName() + " nasceu sem o sangue do dragão (casamento com gente de fora).");
            return true;
        }
    }

    /// <summary>Targaryen recusa casar com gente de fora enquanto houver Targaryen solteiro no reino.</summary>
    [HarmonyPatch(typeof(Actor), nameof(Actor.becomeLoversWith))]
    public static class PatchCasamento
    {
        static bool Prefix(Actor __instance, Actor pTarget)
        {
            long t0 = Medidor.Inicio();
            try { return !Casamento.Recusar(__instance, pTarget); }
            catch { return true; }
            finally { Medidor.Fim(Medidor.CASAMENTO, t0); }
        }
    }
}
