using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;

namespace CasaTargaryen
{
    /// <summary>Genes de um dragão. Cada valor vai de 0 a 1.</summary>
    public class GenesDragao
    {
        public const int COR_CORPO = 0, COR_ASA = 1, SATURACAO = 2, BRILHO = 3, TAMANHO = 4, PESCOCO = 5,
            CAUDA = 6, ASA = 7, CHIFRES = 8, CHIFRE_LEN = 9, ESPINHOS = 10, PADRAO = 11, COR_OLHO = 12,
            FOCINHO = 13, CORPO_LONGO = 14, ASA_FORMA = 15;
        public const int TOTAL = 16;

        public readonly float[] v = new float[TOTAL];
        public int geracao;

        static readonly System.Random rng = new System.Random();

        public float this[int i] => v[i];

        public static GenesDragao Aleatorio()
        {
            var g = new GenesDragao();
            for (int i = 0; i < TOTAL; i++) g.v[i] = (float)rng.NextDouble();
            return g;
        }

        public static GenesDragao Cruzar(GenesDragao pai, GenesDragao mae)
        {
            var f = new GenesDragao();
            f.geracao = Math.Max(pai.geracao, mae.geracao) + 1;
            for (int i = 0; i < TOTAL; i++)
            {
                float herdado = rng.NextDouble() < 0.5 ? pai.v[i] : mae.v[i];
                float media = (pai.v[i] + mae.v[i]) / 2f;
                float x = (herdado + media) / 2f;
                x += (float)(Gauss() * 0.06);                  // mutação pequena
                if (rng.NextDouble() < 0.05) x = (float)rng.NextDouble(); // mutação rara
                if (i == COR_CORPO || i == COR_ASA || i == COR_OLHO)
                    x = x - (float)Math.Floor(x);
                else
                    x = Math.Max(0f, Math.Min(1f, x));
                f.v[i] = x;
            }
            return f;
        }

        static double Gauss()
        {
            double u1 = 1.0 - rng.NextDouble(), u2 = rng.NextDouble();
            return Math.Sqrt(-2.0 * Math.Log(u1)) * Math.Sin(2.0 * Math.PI * u2);
        }

        public string Salvar()
        {
            var sb = new StringBuilder();
            sb.Append(geracao.ToString(CultureInfo.InvariantCulture));
            for (int i = 0; i < TOTAL; i++) sb.Append(',').Append(v[i].ToString("0.####", CultureInfo.InvariantCulture));
            return sb.ToString();
        }

        public static GenesDragao Ler(string s)
        {
            var p = s.Split(',');
            var g = new GenesDragao();
            g.geracao = int.Parse(p[0], CultureInfo.InvariantCulture);
            for (int i = 0; i < TOTAL && i + 1 < p.Length; i++)
                g.v[i] = float.Parse(p[i + 1], CultureInfo.InvariantCulture);
            return g;
        }
    }

    /// <summary>Guarda os genes de todos os dragões (por id do ator) num arquivo da pasta do mod.</summary>
    public static class BancoGenes
    {
        static readonly Dictionary<long, GenesDragao> _genes = new Dictionary<long, GenesDragao>();
        static string _arquivo;
        static bool _mudou;

        public static void Iniciar(string pastaMod)
        {
            _arquivo = Path.Combine(pastaMod, "genes_dragoes.txt");
            Arquivo.Esperar(); // não lê o arquivo enquanto ele ainda está sendo gravado
            _genes.Clear();
            _mudou = false;
            if (!File.Exists(_arquivo)) return;
            foreach (string linha in File.ReadAllLines(_arquivo))
            {
                int sep = linha.IndexOf(';');
                if (sep <= 0) continue;
                try { _genes[long.Parse(linha.Substring(0, sep))] = GenesDragao.Ler(linha.Substring(sep + 1)); }
                catch { }
            }
        }

        public static GenesDragao Obter(Actor dragao)
        {
            long id = dragao.getID();
            if (!_genes.TryGetValue(id, out GenesDragao g))
            {
                g = GenesDragao.Aleatorio();
                _genes[id] = g;
                _mudou = true;
            }
            return g;
        }

        public static bool Tem(Actor dragao) => _genes.ContainsKey(dragao.getID());

        public static void Definir(Actor dragao, GenesDragao g)
        {
            _genes[dragao.getID()] = g;
            _mudou = true;
        }

        public static void SalvarSeMudou(bool sempre = false)
        {
            if ((!_mudou && !sempre) || _arquivo == null) return;
            _mudou = false;
            var linhas = new List<string>();
            // dragões que não existem mais saem do arquivo (senão ele cresce para sempre)
            var mortos = new List<long>();
            foreach (var par in _genes) if (!Arquivo.Existe(par.Key)) mortos.Add(par.Key);
            foreach (long id in mortos) _genes.Remove(id);
            foreach (var par in _genes) linhas.Add(par.Key + ";" + par.Value.Salvar());
            Arquivo.Gravar(_arquivo, linhas);
        }
    }
}
