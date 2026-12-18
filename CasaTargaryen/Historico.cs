using System;
using System.Collections.Generic;
using System.Text;
using UnityEngine;

namespace CasaTargaryen
{
    public class Montador
    {
        public long donoId;
        public string nome;
        public int anoInicio;
        public int anoFim = -1;     // -1 = ainda é o montador
        public string comoComecou;  // "nasceu para", "reivindicou", "tomou de outra casa"
        public string comoAcabou;   // "morreu", "perdeu o dragão"
    }

    /// <summary>
    /// De quem é cada dragão e quem já o montou.
    /// Abra um dragão com a lupa: o dono atual e o histórico aparecem na tela (ou aperte H).
    /// Fica salvo em linhagem.txt (linhas "H;...").
    /// </summary>
    public static class Historico
    {
        static readonly Dictionary<long, List<Montador>> _hist = new Dictionary<long, List<Montador>>();

        public static int AnoAtual()
        {
            try { return Date.getCurrentYear(); } catch { return 0; }
        }

        static string Limpo(string s) => (s ?? "?").Replace(";", ",").Replace("\n", " ");

        public static List<Montador> De(long dragaoId) =>
            _hist.TryGetValue(dragaoId, out var l) ? l : null;

        /// <summary>Um novo montador ficou com o dragão.</summary>
        public static void Registrar(Actor dragao, Actor dono, string comoComecou)
        {
            if (dragao == null || dono == null) return;
            long id = dragao.getID();
            if (!_hist.TryGetValue(id, out var l)) _hist[id] = l = new List<Montador>();
            if (l.Count > 0 && l[l.Count - 1].anoFim < 0)
            {
                if (l[l.Count - 1].donoId == dono.getID()) return; // já é ele
                Encerrar(id, "perdeu o dragão");
            }
            l.Add(new Montador { donoId = dono.getID(), nome = dono.getName(), anoInicio = AnoAtual(), comoComecou = comoComecou });
        }

        /// <summary>O montador atual deixou de ser (morreu ou perdeu o dragão).</summary>
        public static void Encerrar(long dragaoId, string motivo)
        {
            if (!_hist.TryGetValue(dragaoId, out var l) || l.Count == 0) return;
            Montador m = l[l.Count - 1];
            if (m.anoFim >= 0) return;
            m.anoFim = AnoAtual();
            m.comoAcabou = motivo;
        }

        public static string Texto(Actor dragao, Actor donoAtual)
        {
            var sb = new StringBuilder();
            string casa = dragao.kingdom != null ? dragao.kingdom.name : "sem reino";
            sb.Append(dragao.getName()).Append(" (").Append(casa).Append(")\n");
            // vida do dragão: dá para ver que ele leva dano e pode morrer
            try { sb.Append("Vida: ").Append(dragao.getHealth()).Append(" / ").Append(dragao.getMaxHealth()).Append('\n'); } catch { }
            if (donoAtual != null && donoAtual.isAlive())
            {
                sb.Append("Dono: ").Append(donoAtual.getName());
                if (donoAtual.isKing()) sb.Append(" (rei)");
                sb.Append(Cavalgada.EstaMontado(donoAtual) ? " - montado agora" : " - a pé");
                sb.Append('\n');
                sb.Append("Onde está: ").Append(Onde(donoAtual, dragao)).Append('\n');
                sb.Append("(seta vermelha em cima dele(a) - aperte J para a câmera ir até lá)\n");
            }
            else sb.Append(Toca.EstaGuardado(dragao) ? "Sem dono - guardado no Fosso\n" : "Sem dono\n");

            var l = De(dragao.getID());
            if (l == null || l.Count == 0) { sb.Append("Ninguém montou este dragão ainda."); return sb.ToString(); }
            sb.Append("Montadores:");
            for (int i = 0; i < l.Count; i++)
            {
                Montador m = l[i];
                sb.Append('\n').Append(i + 1).Append(". ").Append(m.nome).Append(" - ");
                if (m.anoFim < 0) sb.Append("desde o ano ").Append(m.anoInicio);
                else sb.Append("ano ").Append(m.anoInicio).Append(" a ").Append(m.anoFim).Append(" (").Append(m.comoAcabou).Append(')');
                if (!string.IsNullOrEmpty(m.comoComecou)) sb.Append(", ").Append(m.comoComecou);
            }
            return sb.ToString();
        }

        /// <summary>Onde o montador está, em palavras: cidade e distância/direção a partir do dragão.</summary>
        public static string Onde(Actor dono, Actor dragao)
        {
            if (Cavalgada.EstaMontado(dono)) return "em cima do dragão";
            string cidade = null;
            try { if (dono.city != null) cidade = dono.city.name; } catch { }
            string txt = cidade != null ? "em " + cidade : "fora de qualquer cidade";
            WorldTile a = dono.current_tile, b = dragao.current_tile;
            if (a == null || b == null) return txt;
            int dx = a.x - b.x, dy = a.y - b.y;
            int dist = Mathf.RoundToInt(Mathf.Sqrt(dx * dx + dy * dy));
            if (dist <= 3) return txt + ", junto do dragão";
            return txt + ", a " + dist + " casas " + Direcao(dx, dy) + " do dragão";
        }

        // no mapa do jogo o y cresce para cima (norte)
        static string Direcao(int dx, int dy)
        {
            float ang = Mathf.Atan2(dy, dx) * Mathf.Rad2Deg; // 0 = leste, 90 = norte
            string[] nomes = { "a leste", "a nordeste", "ao norte", "a noroeste", "a oeste", "a sudoeste", "ao sul", "a sudeste" };
            int i = Mathf.RoundToInt(Mathf.Repeat(ang, 360f) / 45f) % 8;
            return nomes[i];
        }

        // ---------------- salvar / carregar ----------------
        public static void Salvar(List<string> linhas)
        {
            foreach (var par in _hist)
                foreach (Montador m in par.Value)
                    linhas.Add("H;" + par.Key + ";" + m.donoId + ";" + Limpo(m.nome) + ";" + m.anoInicio + ";" + m.anoFim + ";" +
                               Limpo(m.comoComecou) + ";" + Limpo(m.comoAcabou));
        }

        public static void Limpar() => _hist.Clear();

        /// <summary>Esquece o histórico de dragões que já morreram.</summary>
        public static void Podar()
        {
            var mortos = new List<long>();
            foreach (long id in _hist.Keys) if (!Arquivo.Existe(id)) mortos.Add(id);
            foreach (long id in mortos) _hist.Remove(id);
        }

        public static void Ler(string[] p)
        {
            if (p.Length < 6) return;
            long dragao = long.Parse(p[1]);
            if (!_hist.TryGetValue(dragao, out var l)) _hist[dragao] = l = new List<Montador>();
            l.Add(new Montador
            {
                donoId = long.Parse(p[2]),
                nome = p[3],
                anoInicio = int.Parse(p[4]),
                anoFim = int.Parse(p[5]),
                comoComecou = p.Length > 6 && p[6] != "?" ? p[6] : null,
                comoAcabou = p.Length > 7 && p[7] != "?" ? p[7] : null,
            });
        }
    }
}
