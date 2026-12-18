using System;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using UnityEngine;

namespace CasaTargaryen
{
    /// <summary>
    /// Casos fora do casamento: de vez em quando um Targaryen adulto tem um filho com alguém que NÃO é o seu par.
    /// O filho nasce bastardo (sobrenome Snow, traço Semente do Dragão) pela regra que já existe na Linhagem
    /// (pais que não são um casal). Antes quase nunca nascia bastardo: o jogo só faz filhos entre casais.
    /// Respeita o limite de filhos da família (Familia.cs) e não envolve parentes.
    /// </summary>
    public static class Casos
    {
        public static float CHANCE = 0.15f;     // chance por casa a cada verificação
        public static float INTERVALO = 60f;    // tempo do mundo entre verificações

        static float _proximo;
        static readonly MethodInfo mNasceu = AccessTools.Method(typeof(Actor), "justBorn");

        public static void Zerar() { _proximo = 0f; }

        public static void Verificar(List<Kingdom> casas)
        {
            if (CHANCE <= 0f || Tempo.Agora < _proximo) return;
            if (_proximo <= 0f) { _proximo = Tempo.Agora + INTERVALO; return; } // espera um pouco depois de abrir o mundo
            _proximo = Tempo.Agora + INTERVALO;
            foreach (Kingdom k in casas)
            {
                if (k == null || !k.isAlive() || UnityEngine.Random.value > CHANCE) continue;
                try { Tentar(k); }
                catch (Exception e) { ModClass.Erro("Casos: " + e.Message); }
            }
        }

        static bool PodeTerFilho(Actor a) =>
            a != null && a.isAlive() && a.asset != null && a.asset.id != "dragon" && a.isAdult() && a.isBreedingAge() && a.canBreed();

        static void Tentar(Kingdom k)
        {
            // o Targaryen do caso: legítimo, adulto, que ainda pode ter filho (canBreed já aplica o limite da família)
            var targaryens = new List<Actor>();
            var outros = new List<Actor>();
            foreach (Actor a in k.getUnits())
            {
                if (!PodeTerFilho(a)) continue;
                if (a.hasTrait(ModClass.TRAIT_ID) && Linhagem.EhLegitimo(a)) targaryens.Add(a);
                else if (!a.hasTrait(ModClass.TRAIT_ID) && !a.hasTrait(Linhagem.SEMENTE_ID)) outros.Add(a);
            }
            if (targaryens.Count == 0 || outros.Count == 0) return;
            Actor t = targaryens[UnityEngine.Random.Range(0, targaryens.Count)];

            // o outro: do sexo oposto, mesma espécie, não é o par dele, nem parente; de preferência da mesma cidade
            Actor escolhido = null;
            int melhor = int.MaxValue;
            foreach (Actor o in outros)
            {
                if (o == t.lover || o.asset != t.asset || o.isSexFemale() == t.isSexFemale()) continue;
                if (Casamento.Parentes(t, o)) continue;
                int nota = (o.city == t.city ? 0 : 1000) + UnityEngine.Random.Range(0, 100);
                if (nota < melhor) { melhor = nota; escolhido = o; }
            }
            if (escolhido == null) return;

            Actor mae = t.isSexFemale() ? t : escolhido, pai = mae == t ? escolhido : t;
            Actor bebe = BabyMaker.makeBaby(mae, pai, ActorSex.None, false, 0, mae.current_tile, true, false);
            if (bebe == null) return;
            try { mNasceu?.Invoke(bebe, null); } catch { }
            ModClass.Aviso("Escândalo! " + t.getName() + " teve um filho(a) fora do casamento com " + escolhido.getName() +
                           ": nasce um(a) Snow.");
        }
    }
}
