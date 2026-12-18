using System;
using HarmonyLib;

namespace CasaTargaryen
{
    /// <summary>
    /// O dragão não fere a própria gente:
    /// - golpes e fogo de um dragão não acertam ninguém do mesmo reino;
    /// - quem está montado não se queima com o fogo (está lá em cima, no dragão);
    /// - ninguém do reino se queima com o fogo sem autor (chão em chamas) perto de um dragão do reino;
    /// - o dragão não se queima com o próprio fogo nem com o do seu reino.
    /// Dragões e guerreiros INIMIGOS continuam ferindo normalmente.
    /// </summary>
    public static class Protecao
    {
        public static bool EhDragao(BaseSimObject o)
        {
            Actor a = o as Actor;
            return a != null && a.asset != null && a.asset.id == "dragon";
        }

        static bool DaCasa(Actor a) =>
            a != null && (a.hasTrait(ModClass.TRAIT_ID) || a.hasTrait(Linhagem.SEMENTE_ID));

        /// <summary>Tem dragão do mesmo reino perto? (fogo sem autor perto dele é fogo do dragão)</summary>
        static bool DragaoAmigoPerto(Actor a)
        {
            if (a.kingdom == null || a.current_tile == null) return false;
            foreach (Actor d in ModClass.DragoesDe(a.kingdom))
            {
                if (d == null || d.current_tile == null) continue;
                int dx = d.current_tile.x - a.current_tile.x, dy = d.current_tile.y - a.current_tile.y;
                if (dx * dx + dy * dy <= 12 * 12) return true;
            }
            return false;
        }

        /// <summary>true = este golpe não deve acontecer.</summary>
        public static bool Bloquear(Actor alvo, AttackType tipo, BaseSimObject atacante)
        {
            if (alvo == null) return false;

            // dragão DENTRO do fosso (escondido) está protegido pelas paredes: só o fosso destruído o atinge
            if (Toca.ESCONDER && Toca.EstaGuardado(alvo)) return true;

            // DRAGÃO: não se queima com o próprio fogo nem com o chão em chamas que ele mesmo deixou.
            // Fogo de dragão INIMIGO (ou de gente de outro reino) continua ferindo.
            if (EhDragao(alvo))
            {
                if (tipo != AttackType.Fire) return false;
                if (atacante == null) return true;                                   // chão pegando fogo / queimando
                Actor quem = atacante as Actor;
                return quem == alvo || (quem != null && quem.kingdom != null && quem.kingdom == alvo.kingdom);
            }

            // dragão acertando alguém do próprio reino
            if (EhDragao(atacante))
            {
                Actor d = (Actor)atacante;
                if (d.kingdom != null && d.kingdom == alvo.kingdom) return true;
                // sangue valiriano: dragão SELVAGEM não fere Targaryen nem Snow
                return AlvoDragao.ReinoDoDragao(d) == null && DaCasa(alvo);
            }

            if (tipo != AttackType.Fire) return false;
            if (atacante != null) return false;                    // fogo de outra pessoa (mago inimigo etc.)
            if (Cavalgada.EstaMontado(alvo)) return true;          // montado não se queima
            // fogo sem autor (chão em chamas, gente queimando) perto de um dragão do reino é o fogo dele:
            // protege TODO o povo do reino, não só a Casa (antes soldados e moradores se queimavam)
            return DragaoAmigoPerto(alvo);
        }
    }

    [HarmonyPatch(typeof(Actor), "getHit")]
    public static class PatchSemDanoDoProprioDragao
    {
        static bool Prefix(Actor __instance, AttackType pAttackType, BaseSimObject pAttacker)
        {
            long t0 = Medidor.Inicio();
            try { return !Protecao.Bloquear(__instance, pAttackType, pAttacker); }
            catch { return true; }
            finally { Medidor.Fim(Medidor.DANO, t0); }
        }
    }

    /// <summary>O fogo do dragão não deixa queimando ninguém do mesmo reino.</summary>
    [HarmonyPatch(typeof(ActionLibrary), "addBurningEffectOnTarget")]
    public static class PatchSemQueimarAmigos
    {
        static bool Prefix(BaseSimObject pSelf, BaseSimObject pTarget, ref bool __result)
        {
            try
            {
                Actor alvo = pTarget as Actor, d = pSelf as Actor;
                if (alvo == null || !Protecao.EhDragao(d)) return true;
                if (d.kingdom != null && d.kingdom == alvo.kingdom) { __result = false; return false; }
            }
            catch { }
            return true;
        }
    }
}
