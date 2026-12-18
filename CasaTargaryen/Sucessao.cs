using System;
using System.Collections.Generic;
using HarmonyLib;

namespace CasaTargaryen
{
    /// <summary>
    /// Quando o rei de uma Casa Targaryen morre, o trono fica na linhagem.
    /// O jogo escolhe o novo rei pelo clã real, depois pelo líder da capital, depois por qualquer líder,
    /// sem olhar o sangue: por isso uma pessoa qualquer de fora assumia. Agora, na hora da coroação,
    /// se o escolhido não é Targaryen legítimo, a coroa vai para o herdeiro:
    ///   1) filhos legítimos do rei que morreu (adultos primeiro, o mais velho antes);
    ///   2) qualquer outro Targaryen legítimo do reino (adultos primeiro, o mais velho antes);
    ///   3) se não sobrou nenhum: um Snow adulto do reino é legitimado e coroado.
    /// Só se não houver nem bastardo é que o jogo escolhe sozinho (a casa perde o trono).
    /// </summary>
    public static class Sucessao
    {
        // reino -> último rei Targaryen visto (para saber quem são os filhos dele)
        static readonly Dictionary<long, long> _ultimoRei = new Dictionary<long, long>();

        /// <summary>Chamado a cada ciclo para cada casa com rei: guarda quem é o rei.</summary>
        public static void Anotar(Kingdom k)
        {
            if (k != null && k.king != null) _ultimoRei[k.getID()] = k.king.getID();
        }

        public static void Zerar() => _ultimoRei.Clear();

        static bool FilhoDe(Actor a, long pai)
        {
            if (pai == 0) return false;
            Interno.Pais(a, out long p1, out long p2);
            return p1 == pai || p2 == pai;
        }

        /// <summary>Melhor herdeiro Targaryen do reino (ou null). bastardo = o escolhido é um Snow.</summary>
        public static Actor Herdeiro(Kingdom k, out bool bastardo)
        {
            bastardo = false;
            _ultimoRei.TryGetValue(k.getID(), out long reiAntigo);
            Actor melhor = null, melhorSnow = null;
            int prioridade = int.MaxValue, idadeMelhor = -1, idadeSnow = -1;
            foreach (Actor a in k.getUnits())
            {
                if (a == null || !a.isAlive() || a.asset == null || a.asset.id == "dragon") continue;
                if (a.hasTrait(ModClass.TRAIT_ID) && Linhagem.EhLegitimo(a))
                {
                    int p = FilhoDe(a, reiAntigo) ? 0 : 1;   // filhos do rei antes dos outros
                    if (!a.isAdult()) p += 2;               // adultos antes das crianças
                    int idade = a.getAge();
                    if (p < prioridade || (p == prioridade && idade > idadeMelhor))
                    {
                        prioridade = p; idadeMelhor = idade; melhor = a;
                    }
                }
                else if (Linhagem.EhBastardo(a) && a.isAdult() && a.getAge() > idadeSnow)
                {
                    idadeSnow = a.getAge(); melhorSnow = a;
                }
            }
            if (melhor != null) return melhor;
            bastardo = melhorSnow != null;
            return melhorSnow;
        }

        static bool ServeComoRei(Actor a) => a != null && a.hasTrait(ModClass.TRAIT_ID) && Linhagem.EhLegitimo(a);

        /// <summary>Antes da coroação: troca o escolhido do jogo pelo herdeiro Targaryen, se precisar.</summary>
        public static void Corrigir(Kingdom k, ref Actor escolhido)
        {
            if (k == null || !Danca.EhCasaTargaryen(k) || ServeComoRei(escolhido)) return;
            Actor herdeiro = Herdeiro(k, out bool bastardo);
            if (herdeiro == null || herdeiro == escolhido) return;

            if (bastardo) Linhagem.TornarLegitimo(herdeiro, true); // Snow legitimado para salvar a casa

            // prepara o herdeiro como o próprio jogo faz: deixa de ser guerreiro/líder de cidade e vai para a capital
            try { herdeiro.stopBeingWarrior(); } catch { }
            try { if (herdeiro.isCityLeader() && herdeiro.city != null) herdeiro.city.removeLeader(); } catch { }
            try { if (k.hasCapital() && k.capital != null && herdeiro.city != k.capital) herdeiro.joinCity(k.capital); } catch { }

            string fora = escolhido != null ? escolhido.getName() : "alguém de fora";
            escolhido = herdeiro;
            ModClass.Aviso("O trono fica com o sangue do dragão: " + herdeiro.getName() + " é coroado(a) no lugar de " + fora + "!");
        }
    }

    [HarmonyPatch(typeof(Kingdom), nameof(Kingdom.setKing))]
    public static class PatchSucessao
    {
        static void Prefix(Kingdom __instance, ref Actor pActor, bool pFromLoad)
        {
            if (pFromLoad) return; // carregando o save: o rei salvo continua
            try { Sucessao.Corrigir(__instance, ref pActor); }
            catch (Exception e) { ModClass.Erro("Erro na sucessão Targaryen: " + e.Message); }
        }
    }
}
