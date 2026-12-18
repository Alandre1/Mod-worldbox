using System;
using System.Collections.Generic;
using HarmonyLib;

namespace CasaTargaryen
{
    /// <summary>
    /// Controle de filhos da família Targaryen (para dar para acompanhar quem é filho de quem).
    /// O jogo deixa casais terem filho atrás de filho. Aqui, cada Targaryen (ou Snow) só tem um novo filho se:
    /// - tiver menos de FILHOS_MAX filhos vivos;
    /// - o filho mais novo já tiver pelo menos INTERVALO_ANOS anos.
    /// Para a casa nunca acabar: se ela tiver menos de MINIMO_CASA membros vivos, o limite não vale.
    /// Quem não é da família continua tendo filhos normalmente.
    /// </summary>
    public static class Familia
    {
        public static bool ATIVO = true;
        public static int FILHOS_MAX = 3;
        public static int INTERVALO_ANOS = 3;
        public static int MINIMO_CASA = 6;

        class Info { public int filhos; public int idadeMaisNovo = int.MaxValue; }

        // refeito na linha principal do jogo e só TROCADO de uma vez (o jogo pode perguntar de outra linha)
        static volatile Dictionary<long, Info> _pais = new Dictionary<long, Info>();
        static volatile int _membros = int.MaxValue;
        static float _timer;

        public static void Zerar() { _pais = new Dictionary<long, Info>(); _membros = int.MaxValue; _timer = 0f; }

        static bool DaCasa(Actor a) =>
            a != null && (a.hasTrait(ModClass.TRAIT_ID) || a.hasTrait(Linhagem.SEMENTE_ID));

        /// <summary>Recalcula quantos filhos vivos cada Targaryen tem (a cada ~3 s do relógio do mod).</summary>
        public static void Atualizar(float dt)
        {
            _timer += dt;
            if (_timer < 3f) return;
            _timer = 0f;
            var pais = new Dictionary<long, Info>();
            int membros = 0;
            List<Actor> todos = World.world.units.getSimpleList();
            for (int i = 0; i < todos.Count; i++)
            {
                Actor a = todos[i];
                if (a == null || !a.isAlive() || !DaCasa(a)) continue;
                membros++;
                // a família não luta A PÉ: quem virou soldado volta para casa (só vai à guerra montado no dragão).
                // Antes Targaryen e Snow morriam como soldados comuns e a casa perdia herdeiros e cavaleiros.
                try { if (a.isWarrior() && !Cavalgada.EstaMontado(a)) a.stopBeingWarrior(); } catch { }
                int idade;
                try { idade = a.getAge(); } catch { continue; }
                try
                {
                    // filho de Targaryen nasce Targaryen (ou Snow): basta olhar os pais de quem é da família
                    foreach (Actor p in a.getParents())
                    {
                        long pid = Interno.Id(p);
                        if (pid < 0) continue;
                        if (!pais.TryGetValue(pid, out Info info)) pais[pid] = info = new Info();
                        info.filhos++;
                        if (idade < info.idadeMaisNovo) info.idadeMaisNovo = idade;
                    }
                }
                catch { }
            }
            _pais = pais;
            _membros = membros;
        }

        /// <summary>true = este Targaryen não pode ter outro filho agora.</summary>
        public static bool Bloquear(Actor a)
        {
            if (!ATIVO || !DaCasa(a) || _membros < MINIMO_CASA) return false;
            if (!_pais.TryGetValue(Interno.Id(a), out Info info)) return false; // ainda sem filhos
            return info.filhos >= FILHOS_MAX || info.idadeMaisNovo < INTERVALO_ANOS;
        }
    }

    /// <summary>O jogo não recruta ninguém da família como soldado a pé.</summary>
    [HarmonyPatch(typeof(City), nameof(City.makeWarrior))]
    public static class PatchFamiliaNaoESoldado
    {
        static bool Prefix(Actor pActor)
        {
            try { return pActor == null || !(pActor.hasTrait(ModClass.TRAIT_ID) || pActor.hasTrait(Linhagem.SEMENTE_ID)); }
            catch { return true; }
        }
    }

    /// <summary>O jogo pergunta se a pessoa pode ter filho; casal só tem bebê se os DOIS puderem.</summary>
    [HarmonyPatch(typeof(Actor), nameof(Actor.canBreed))]
    public static class PatchMenosFilhos
    {
        static void Postfix(Actor __instance, ref bool __result)
        {
            if (!__result) return;
            try { if (Familia.Bloquear(__instance)) __result = false; } catch { }
        }
    }
}
