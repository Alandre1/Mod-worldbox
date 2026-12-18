using HarmonyLib;

namespace CasaTargaryen
{
    /// <summary>
    /// Dragão de um reino só ataca INIMIGOS EM GUERRA.
    /// No jogo, o dragão considera alvo qualquer construção (de qualquer reino, até o dele) e qualquer pessoa
    /// que não seja dragão selvagem: por isso os dragões Targaryen queimavam o próprio território.
    /// - hasTarget: para dragão de reino, só vale casa com construção ou gente de um reino em guerra com ele.
    /// - attackTile: o fogo/dano do dragão de reino não cai em casa sem inimigo (protege cidades próprias e de quem está em paz).
    /// Dragões selvagens (sem reino) continuam como no jogo original.
    /// </summary>
    public static class AlvoDragao
    {
        /// <summary>Reino "civilizado" do dragão, ou null se é dragão selvagem.</summary>
        public static Kingdom ReinoDoDragao(Actor dragao)
        {
            try
            {
                Kingdom k = dragao?.kingdom;
                return k != null && k.isAlive() && k.isCiv() ? k : null;
            }
            catch { return null; }
        }

        static bool EmGuerra(Kingdom k, Kingdom outro)
        {
            if (k == null || outro == null || outro == k) return false;
            try { return k.isInWarWith(outro); } catch { return false; }
        }

        /// <summary>
        /// Dragão selvagem: como no jogo (qualquer construção ou pessoa no chão), mas quem tem o sangue
        /// do dragão (Targaryen ou Snow) não é presa. Se só há gente da família nesta casa, não ataca.
        /// </summary>
        public static bool AlvoDeSelvagem(WorldTile t)
        {
            if (t == null) return false;
            try { if (t.building != null) return true; } catch { }
            if (!t.hasUnits()) return false;
            bool achou = false;
            t.doUnits(a =>
            {
                if (a == null || a.position_height > 0f || Protecao.EhDragao(a)) return true;
                if (a.hasTrait(ModClass.TRAIT_ID) || a.hasTrait(Linhagem.SEMENTE_ID)) return true; // sangue valiriano
                achou = true;
                return false;
            });
            return achou;
        }

        /// <summary>Tem construção ou pessoa (no chão) de um reino em guerra com k nesta casa do mapa?</summary>
        public static bool TemInimigo(WorldTile t, Kingdom k)
        {
            if (t == null) return false;
            try
            {
                Building b = t.building;
                if (b != null && b.isUsable() && EmGuerra(k, b.kingdom)) return true;
            }
            catch { }
            if (!t.hasUnits()) return false;
            bool achou = false;
            t.doUnits(a =>
            {
                // como o jogo: quem está no ar não é alvo do ataque no chão
                if (a != null && a.position_height <= 0f && (EmGuerra(k, a.kingdom) || Socorro.EhAlvo(a))) { achou = true; return false; } // agressor da família também
                return true; // continua procurando
            });
            return achou;
        }
    }

    // o jogo pergunta se uma casa do mapa tem alvo para o dragão
    [HarmonyPatch(typeof(Dragon), "hasTarget")] // privado no jogo: nome em texto
    public static class PatchAlvoDoDragao
    {
        static void Postfix(WorldTile __0, Actor __1, ref bool __result)
        {
            if (!__result) return; // nem o jogo achou alvo: nada a fazer
            long t0 = Medidor.Inicio();
            try
            {
                Kingdom k = AlvoDragao.ReinoDoDragao(__1);
                // dragão selvagem: regra do jogo, menos o sangue valiriano (Targaryen e Snow não são presa)
                if (k == null) { __result = AlvoDragao.AlvoDeSelvagem(__0); return; }
                __result = AlvoDragao.TemInimigo(__0, k);
            }
            catch { }
            finally { Medidor.Fim(Medidor.ALVO_DRAGAO, t0); }
        }
    }

    // o dragão cospe fogo / ataca uma casa do mapa
    [HarmonyPatch(typeof(Dragon), "attackTile")] // privado no jogo: nome em texto
    public static class PatchFogoSoEmInimigo
    {
        static bool Prefix(Dragon __instance, WorldTile __0)
        {
            long t0 = Medidor.Inicio();
            try
            {
                Kingdom k = AlvoDragao.ReinoDoDragao(Interno.AtorDoDragao(__instance));
                if (k == null) return true;            // dragão selvagem: queima tudo, como no jogo
                return AlvoDragao.TemInimigo(__0, k);  // dragão de reino: só onde há inimigo
            }
            catch { return true; }
            finally { Medidor.Fim(Medidor.FOGO_DRAGAO, t0); }
        }
    }
}
