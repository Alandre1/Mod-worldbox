using System;
using HarmonyLib;

namespace CasaTargaryen
{
    /// <summary>
    /// Avisa como cada Targaryen morreu (velhice, fome, fogo, arma, afogado...), com a idade.
    /// O jogo não registra isso no log, e sem saber a causa as mortes pareciam acontecer "do nada".
    /// Legítimos aparecem na tela; bastardos só vão para o log.
    /// </summary>
    [HarmonyPatch(typeof(Actor), "die")]
    public static class PatchObituario
    {
        public static bool AVISAR = true; // config: avisos_mortes = sim / nao

        static void Prefix(Actor __instance, AttackType pType)
        {
            long t0 = Medidor.Inicio();
            try { Avisar(__instance, pType); }
            finally { Medidor.Fim(Medidor.MORTE, t0); }
        }

        static void Avisar(Actor __instance, AttackType pType)
        {
            try
            {
                Actor a = __instance;
                if (a == null || !a.isAlive()) return; // já estava morto: não avisa duas vezes
                bool legitimo = a.hasTrait(ModClass.TRAIT_ID), bastardo = a.hasTrait(Linhagem.SEMENTE_ID);
                if (!legitimo && !bastardo) return;

                string msg = "\u2020 " + a.getName() + (a.isKing() ? " (rei/rainha)" : "") + " morreu " + Causa(pType) +
                             ", aos " + a.getAge() + " anos.";
                if (Cavalgada.EstaMontado(a)) msg += " Estava montado(a) no dragão.";
                if (ModClass.TemDragao(a, out Actor dragao)) msg += " " + dragao.getName() + " ficou sem montador.";

                if (legitimo && AVISAR) ModClass.Aviso(msg);
                else ModClass.Info(msg);
            }
            catch { }
        }

        static string Causa(AttackType t)
        {
            switch (t)
            {
                case AttackType.Age: return "de velhice";
                case AttackType.Starvation: return "de fome";
                case AttackType.Fire: return "queimado(a)";
                case AttackType.Weapon: return "em combate";
                case AttackType.Drowning:
                case AttackType.Water: return "afogado(a)";
                case AttackType.Plague: return "de peste";
                case AttackType.Infection: return "de infecção";
                case AttackType.Tumor: return "de tumor";
                case AttackType.AshFever: return "de febre das cinzas";
                case AttackType.Poison: return "envenenado(a)";
                case AttackType.Acid: return "no ácido";
                case AttackType.Eaten: return "devorado(a)";
                case AttackType.Explosion: return "numa explosão";
                case AttackType.Gravity: return "numa queda";
                case AttackType.Divine: return "por poder divino";
                default: return "(causa: " + t + ")";
            }
        }
    }
}
