using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using HarmonyLib;
using UnityEngine;

namespace CasaTargaryen
{
    public class Pessoa
    {
        public long id, pai1, pai2, conjuge;
        public string nome, conjugeNome, casa;
        public bool mulher, rei;
        public char status = 'L';           // L legítimo, B bastardo
        public int anoNasc, anoMorte = -1;  // -1 = vivo
        public readonly List<string> dragoes = new List<string>();
    }

    /// <summary>
    /// Árvore genealógica da Casa Targaryen: guarda todos que tiveram o sangue (vivos e mortos).
    /// G com alguém aberto na lupa: mostra a família dele na tela e abre a árvore completa no navegador.
    /// </summary>
    public static class Arvore
    {
        static readonly Dictionary<long, Pessoa> _pessoas = new Dictionary<long, Pessoa>();
        static readonly HashSet<long> _vistos = new HashSet<long>();
        static readonly FieldInfo fData = AccessTools.Field(typeof(Actor), "data");
        public const int LIMITE = 3000;

        public static Pessoa De(long id) => _pessoas.TryGetValue(id, out var p) ? p : null;

        static void Pais(Actor a, out long p1, out long p2)
        {
            p1 = p2 = 0;
            try
            {
                if (fData?.GetValue(a) is ActorData d) { p1 = d.parent_id_1; p2 = d.parent_id_2; }
            }
            catch { }
        }

        /// <summary>Chamado para cada um que tem o sangue (ou a semente), a cada varredura.</summary>
        public static void Registrar(Actor a, char status)
        {
            long id = a.getID();
            _vistos.Add(id);
            if (!_pessoas.TryGetValue(id, out Pessoa p))
            {
                if (_pessoas.Count >= LIMITE) return;
                p = new Pessoa { id = id, anoNasc = Historico.AnoAtual() - a.getAge() };
                Pais(a, out p.pai1, out p.pai2);
                _pessoas[id] = p;
            }
            p.nome = a.getName();
            p.mulher = Interno.EhMulher(a);
            p.status = status;
            p.anoMorte = -1;
            if (a.kingdom != null) p.casa = a.kingdom.name;
            if (a.isKing()) p.rei = true;
            Actor c = a.lover;
            if (c != null && c.isAlive()) { p.conjuge = c.getID(); p.conjugeNome = c.getName(); }
        }

        /// <summary>Depois da varredura: quem estava vivo e não apareceu mais, morreu.</summary>
        public static void FimDaVarredura()
        {
            int ano = Historico.AnoAtual();
            foreach (Pessoa p in _pessoas.Values)
                if (p.anoMorte < 0 && !_vistos.Contains(p.id) && !Arquivo.Existe(p.id)) p.anoMorte = ano;
            _vistos.Clear();
        }

        public static void AnotarDragao(Actor dono, Actor dragao)
        {
            if (dono == null || dragao == null) return;
            if (!_pessoas.TryGetValue(dono.getID(), out Pessoa p)) return;
            string n = dragao.getName();
            if (!p.dragoes.Contains(n)) p.dragoes.Add(n);
        }

        // ---------------- salvar / carregar (linhas "P;...") ----------------
        static string L(string s) => (s ?? "").Replace(";", ",").Replace("|", "/").Replace("\n", " ");

        public static void Salvar(List<string> linhas)
        {
            foreach (Pessoa p in _pessoas.Values)
                linhas.Add("P;" + p.id + ";" + L(p.nome) + ";" + (p.mulher ? "F" : "M") + ";" + p.pai1 + ";" + p.pai2 + ";" +
                           p.conjuge + ";" + L(p.conjugeNome) + ";" + p.status + ";" + p.anoNasc + ";" + p.anoMorte + ";" +
                           (p.rei ? 1 : 0) + ";" + L(p.casa) + ";" + string.Join("|", p.dragoes.Select(L)));
        }

        public static void Limpar() { _pessoas.Clear(); _vistos.Clear(); }

        public static void Ler(string[] c)
        {
            if (c.Length < 14) return;
            var p = new Pessoa
            {
                id = long.Parse(c[1]), nome = c[2], mulher = c[3] == "F",
                pai1 = long.Parse(c[4]), pai2 = long.Parse(c[5]), conjuge = long.Parse(c[6]), conjugeNome = c[7],
                status = c[8].Length > 0 ? c[8][0] : 'L', anoNasc = int.Parse(c[9]), anoMorte = int.Parse(c[10]),
                rei = c[11] == "1", casa = c[12],
            };
            foreach (string d in c[13].Split('|')) if (d.Length > 0) p.dragoes.Add(d);
            _pessoas[p.id] = p;
        }

        // ---------------- resumo na tela ----------------
        static string Nome(long id)
        {
            if (_pessoas.TryGetValue(id, out var p)) return p.nome;
            try { Actor a = World.world.units.get(id); if (a != null) return a.getName(); } catch { }
            return null;
        }

        public static string Resumo(Actor a)
        {
            Pessoa p = De(a.getID());
            if (p == null) return a.getName() + " não é da Casa Targaryen.";
            var sb = new StringBuilder();
            sb.Append(p.nome).Append(p.status == 'B' ? " (bastardo)" : "").Append(p.rei ? " - rei/rainha" : "");
            sb.Append("\nNasceu no ano ").Append(p.anoNasc).Append(p.anoMorte >= 0 ? ", morreu no ano " + p.anoMorte : "");
            var pais = new[] { Nome(p.pai1), Nome(p.pai2) }.Where(n => n != null).ToList();
            if (pais.Count > 0) sb.Append("\nPais: ").Append(string.Join(" e ", pais));
            if (!string.IsNullOrEmpty(p.conjugeNome)) sb.Append("\nCasado(a) com ").Append(p.conjugeNome);
            var filhos = _pessoas.Values.Where(x => x.pai1 == p.id || x.pai2 == p.id).OrderBy(x => x.anoNasc).Select(x => x.nome).ToList();
            if (filhos.Count > 0) sb.Append("\nFilhos: ").Append(string.Join(", ", filhos));
            var irmaos = _pessoas.Values.Where(x => x.id != p.id && x.pai1 != 0 && (x.pai1 == p.pai1 || x.pai2 == p.pai1 || (p.pai2 != 0 && (x.pai1 == p.pai2 || x.pai2 == p.pai2))))
                                        .Select(x => x.nome).ToList();
            if (irmaos.Count > 0) sb.Append("\nIrmãos: ").Append(string.Join(", ", irmaos));
            if (p.dragoes.Count > 0) sb.Append("\nDragões: ").Append(string.Join(", ", p.dragoes));
            return sb.ToString();
        }

        // ---------------- página com a árvore completa ----------------
        static string H(string s) => (s ?? "").Replace("&", "&amp;").Replace("<", "&lt;").Replace(">", "&gt;");

        static string Cor(string casa)
        {
            if (string.IsNullOrEmpty(casa)) return "#6b6b6b";
            if (casa.Contains("Pretos")) return "#2b2b2b";
            if (casa.Contains("Verdes")) return "#2e6b3a";
            if (casa.Contains("Dourados")) return "#9a7a1c";
            if (casa.Contains("Azuis")) return "#2c4f86";
            if (casa.Contains("Prateados")) return "#7d8590";
            if (casa.Contains("Brancos")) return "#a7a7a7";
            return "#8b1a1a";
        }

        static void Cartao(StringBuilder sb, Pessoa p)
        {
            string classe = "p" + (p.anoMorte >= 0 ? " morto" : "") + (p.status == 'B' ? " bastardo" : "") + (p.rei ? " rei" : "");
            sb.Append("<div class=\"").Append(classe).Append("\" style=\"border-top-color:").Append(Cor(p.casa)).Append("\">");
            if (p.rei) sb.Append("<span class=\"coroa\">&#9813;</span>");
            sb.Append("<b>").Append(H(p.nome)).Append("</b>");
            sb.Append("<small>").Append(p.anoNasc).Append(" &ndash; ").Append(p.anoMorte >= 0 ? p.anoMorte.ToString() : "vivo").Append("</small>");
            if (p.status == 'B') sb.Append("<small class=\"tag\">bastardo</small>");
            if (!string.IsNullOrEmpty(p.conjugeNome)) sb.Append("<small>&#9901; ").Append(H(p.conjugeNome)).Append("</small>");
            if (p.dragoes.Count > 0) sb.Append("<small class=\"drag\">&#128009; ").Append(H(string.Join(", ", p.dragoes))).Append("</small>");
            if (!string.IsNullOrEmpty(p.casa)) sb.Append("<small class=\"casa\">").Append(H(p.casa)).Append("</small>");
            sb.Append("</div>");
        }

        static void Ramo(StringBuilder sb, Pessoa p, Dictionary<long, List<Pessoa>> filhos, HashSet<long> feitos, int prof)
        {
            if (!feitos.Add(p.id) || prof > 40) return;
            sb.Append("<li>");
            Cartao(sb, p);
            if (filhos.TryGetValue(p.id, out var l) && l.Count > 0)
            {
                sb.Append("<ul>");
                foreach (Pessoa f in l.OrderBy(x => x.anoNasc)) Ramo(sb, f, filhos, feitos, prof + 1);
                sb.Append("</ul>");
            }
            sb.Append("</li>");
        }

        /// <summary>Escreve arvore_targaryen.html na pasta do mod e devolve o caminho.</summary>
        public static string GerarPagina()
        {
            // cada filho fica debaixo de um dos pais que está na árvore (o primeiro)
            var filhos = new Dictionary<long, List<Pessoa>>();
            var raizes = new List<Pessoa>();
            foreach (Pessoa p in _pessoas.Values)
            {
                long pai = _pessoas.ContainsKey(p.pai1) ? p.pai1 : (_pessoas.ContainsKey(p.pai2) ? p.pai2 : 0);
                if (pai == 0) { raizes.Add(p); continue; }
                if (!filhos.TryGetValue(pai, out var l)) filhos[pai] = l = new List<Pessoa>();
                l.Add(p);
            }
            int vivos = _pessoas.Values.Count(x => x.anoMorte < 0);
            int reis = _pessoas.Values.Count(x => x.rei);
            int bast = _pessoas.Values.Count(x => x.status == 'B');
            int comDragao = _pessoas.Values.Count(x => x.dragoes.Count > 0);

            var sb = new StringBuilder();
            sb.Append("<!DOCTYPE html><html lang=\"pt-BR\"><head><meta charset=\"utf-8\"><title>Árvore da Casa Targaryen</title><style>")
              .Append("body{margin:0;background:#15110f;color:#eee;font-family:Georgia,serif}")
              .Append("header{padding:20px 28px;border-bottom:2px solid #8b1a1a;background:#1d1714}")
              .Append("h1{margin:0;font-size:26px;color:#e9d9b5;letter-spacing:1px}")
              .Append(".info{color:#b9a98c;font-size:14px;margin-top:6px}")
              .Append(".leg{font-size:13px;color:#b9a98c;margin-top:8px}.leg span{margin-right:16px}")
              .Append(".arvore{padding:24px;overflow:auto}")
              .Append(".arvore ul{padding-top:18px;position:relative;display:flex;justify-content:center;margin:0;padding-left:0}")
              .Append(".arvore li{list-style:none;text-align:center;position:relative;padding:18px 6px 0}")
              .Append(".arvore li::before,.arvore li::after{content:'';position:absolute;top:0;right:50%;border-top:2px solid #6e5a45;width:50%;height:18px}")
              .Append(".arvore li::after{right:auto;left:50%;border-left:2px solid #6e5a45}")
              .Append(".arvore li:only-child::after,.arvore li:only-child::before{display:none}.arvore li:only-child{padding-top:0}")
              .Append(".arvore li:first-child::before,.arvore li:last-child::after{border:0 none}")
              .Append(".arvore li:last-child::before{border-right:2px solid #6e5a45;border-radius:0 6px 0 0}")
              .Append(".arvore li:first-child::after{border-radius:6px 0 0 0}")
              .Append(".arvore ul ul::before{content:'';position:absolute;top:0;left:50%;border-left:2px solid #6e5a45;height:18px}")
              .Append(".arvore>ul{padding-top:0}")
              .Append(".p{display:inline-block;min-width:130px;max-width:190px;background:#f1e7d2;color:#2a1f17;border-radius:6px;border-top:6px solid #8b1a1a;padding:8px 10px;box-shadow:0 2px 6px #0008;position:relative}")
              .Append(".p b{display:block;font-size:14px}.p small{display:block;font-size:12px;color:#5d4c3c;margin-top:2px}")
              .Append(".p.morto{background:#cbc3b5;opacity:.85}.p.morto b{text-decoration:line-through #8885}")
              .Append(".p.bastardo{border-style:dashed;border-width:6px 2px 2px;border-color:#8b1a1a}")
              .Append(".p .tag{color:#8b1a1a;font-style:italic}.p .drag{color:#8b1a1a;font-weight:bold}.p .casa{color:#7a6a58;font-style:italic}")
              .Append(".coroa{position:absolute;top:-16px;left:50%;transform:translateX(-50%);color:#d4a017;font-size:20px;text-shadow:0 1px 2px #000}")
              .Append("</style></head><body><header><h1>&#128009; Casa Targaryen &mdash; árvore genealógica</h1>")
              .Append("<div class=\"info\">Ano ").Append(Historico.AnoAtual()).Append(" &middot; ").Append(_pessoas.Count).Append(" pessoas &middot; ")
              .Append(vivos).Append(" vivas &middot; ").Append(reis).Append(" reis/rainhas &middot; ").Append(bast).Append(" bastardos &middot; ")
              .Append(comDragao).Append(" montaram dragão</div>")
              .Append("<div class=\"leg\"><span>&#9813; rei/rainha</span><span>&#9901; casado(a) com</span><span>&#128009; dragões</span>")
              .Append("<span>borda tracejada = bastardo</span><span>cinza riscado = morto</span><span>cor do topo = casa</span></div></header><div class=\"arvore\">");
            if (_pessoas.Count == 0) sb.Append("<p>Ainda não há ninguém com o Sangue do Dragão neste mundo.</p>");
            var feitos = new HashSet<long>();
            foreach (Pessoa r in raizes.OrderBy(x => x.anoNasc))
            {
                sb.Append("<ul>");
                Ramo(sb, r, filhos, feitos, 0);
                sb.Append("</ul>");
            }
            sb.Append("</div></body></html>");

            string caminho = Path.Combine(ModClass._pastaMod ?? "", "arvore_targaryen.html");
            File.WriteAllText(caminho, sb.ToString(), new UTF8Encoding(false));
            return caminho;
        }
    }
}
