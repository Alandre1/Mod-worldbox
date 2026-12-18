using System;
using System.Collections.Generic;
using UnityEngine;

namespace CasaTargaryen
{
    public enum Estagio { Filhote, Jovem, Adulto, Anciao }
    public enum Montaria { Nenhuma, Montador, Montadora }

    /// <summary>Uma pose de animação (mesmos parâmetros do dragao3.py).</summary>
    public class PoseDragao
    {
        public float pitch, asa, dobra, boca, fogo, patas, pescoco, cauda, peito, bob;
        public float fase; // float: os quadros intermediários ficam "entre" duas fases (ondulação da cauda contínua)
        public PoseDragao(float asa = 0, float pitch = 0, float dobra = 0, float boca = 0, float fogo = 0, float patas = 0,
                          float pescoco = 0, float cauda = 0, float peito = 0, float bob = 0, float fase = 0)
        {
            this.asa = asa; this.pitch = pitch; this.dobra = dobra; this.boca = boca; this.fogo = fogo; this.patas = patas;
            this.pescoco = pescoco; this.cauda = cauda; this.peito = peito; this.bob = bob; this.fase = fase;
        }
    }

    public static class Animacoes
    {
        /// <summary>
        /// Quantos quadros cada pose-chave vira (a pose original + intermediários).
        /// Ex.: voo tinha 6 poses -> 18 quadros. A duração da batida de asa continua a mesma:
        /// o PatchDragao acelera o relógio da animação na mesma proporção.
        /// </summary>
        public static readonly Dictionary<string, int> SUAVIDADE = new Dictionary<string, int>
        {
            ["voo"] = 3, ["subida"] = 3, ["pairar"] = 3, ["planar"] = 4, ["dormindo"] = 4,
            ["fogo"] = 2, ["mergulho"] = 2
        };
        static readonly HashSet<string> NAO_REPETE = new HashSet<string> { "fogo" }; // o sopro não volta ao começo

        /// <summary>Todas as animações já com os quadros intermediários.</summary>
        public static readonly Dictionary<string, PoseDragao[]> Todas = Suavizar(Base());

        static Dictionary<string, PoseDragao[]> Suavizar(Dictionary<string, PoseDragao[]> chaves)
        {
            var r = new Dictionary<string, PoseDragao[]>();
            foreach (var par in chaves)
            {
                int f = SUAVIDADE.TryGetValue(par.Key, out int x) ? Mathf.Max(1, x) : 1;
                r[par.Key] = Intermediarios(par.Value, f, !NAO_REPETE.Contains(par.Key));
            }
            return r;
        }

        /// <summary>
        /// Cria f quadros por pose usando curva Catmull-Rom (passa exatamente pelas poses originais,
        /// mas faz a asa acelerar e frear suavemente em vez de ir em linha reta de uma pose a outra).
        /// </summary>
        static PoseDragao[] Intermediarios(PoseDragao[] k, int f, bool ciclo)
        {
            int n = k.Length;
            if (f <= 1 || n < 2) return k;
            int segmentos = ciclo ? n : n - 1;
            var saida = new List<PoseDragao>();
            for (int i = 0; i < segmentos; i++)
            {
                PoseDragao p0 = k[Idx(i - 1, n, ciclo)], p1 = k[i], p2 = k[Idx(i + 1, n, ciclo)], p3 = k[Idx(i + 2, n, ciclo)];
                for (int s = 0; s < f; s++)
                {
                    float t = s / (float)f;
                    saida.Add(new PoseDragao(
                        asa: Cr(p0.asa, p1.asa, p2.asa, p3.asa, t),
                        pitch: Cr(p0.pitch, p1.pitch, p2.pitch, p3.pitch, t),
                        dobra: Mathf.Clamp01(Cr(p0.dobra, p1.dobra, p2.dobra, p3.dobra, t)),
                        boca: Mathf.Clamp01(Cr(p0.boca, p1.boca, p2.boca, p3.boca, t)),
                        fogo: Mathf.Clamp01(Cr(p0.fogo, p1.fogo, p2.fogo, p3.fogo, t)),
                        patas: Mathf.Clamp01(Cr(p0.patas, p1.patas, p2.patas, p3.patas, t)),
                        pescoco: Cr(p0.pescoco, p1.pescoco, p2.pescoco, p3.pescoco, t),
                        cauda: Cr(p0.cauda, p1.cauda, p2.cauda, p3.cauda, t),
                        peito: Cr(p0.peito, p1.peito, p2.peito, p3.peito, t),
                        bob: Cr(p0.bob, p1.bob, p2.bob, p3.bob, t),
                        fase: p1.fase + t)); // a fase anda sempre para a frente (sem pulo para trás)
                }
            }
            if (!ciclo) saida.Add(k[n - 1]); // o último quadro do sopro (fogo no máximo) fica igual ao original
            return saida.ToArray();
        }

        static int Idx(int i, int n, bool ciclo) => ciclo ? ((i % n) + n) % n : Mathf.Clamp(i, 0, n - 1);

        static float Cr(float p0, float p1, float p2, float p3, float t)
        {
            float t2 = t * t, t3 = t2 * t;
            return 0.5f * (2f * p1 + (-p0 + p2) * t + (2f * p0 - 5f * p1 + 4f * p2 - p3) * t2 + (-p0 + 3f * p1 - 3f * p2 + p3) * t3);
        }

        /// <summary>As poses-chave originais (as do dragao3.py).</summary>
        static Dictionary<string, PoseDragao[]> Base() => new Dictionary<string, PoseDragao[]>
        {
            ["voo"] = new[]
            {
                new PoseDragao(asa: 75, bob: -2, cauda: .3f, fase: 0), new PoseDragao(asa: 45, bob: -1, cauda: .15f, fase: 1),
                new PoseDragao(asa: 5, bob: 0, cauda: 0, fase: 2), new PoseDragao(asa: -35, bob: 1, cauda: -.15f, fase: 3),
                new PoseDragao(asa: -55, bob: 2, cauda: -.3f, fase: 4), new PoseDragao(asa: 20, bob: 0, cauda: 0, fase: 5)
            },
            ["fogo"] = new[]
            {
                new PoseDragao(asa: 30, pescoco: -14, peito: .5f, boca: .15f, fase: 0),
                new PoseDragao(asa: 20, pescoco: -8, peito: 1, boca: .35f, fase: 1),
                new PoseDragao(asa: 10, pescoco: 4, peito: .6f, boca: .9f, fogo: .35f, fase: 2),
                new PoseDragao(asa: 0, pescoco: 6, peito: .3f, boca: 1, fogo: .8f, fase: 3),
                new PoseDragao(asa: -10, pescoco: 6, peito: .2f, boca: 1, fogo: 1, fase: 4),
                new PoseDragao(asa: 0, pescoco: 4, peito: .1f, boca: .9f, fogo: .9f, fase: 5)
            },
            ["mergulho"] = new[]
            {
                new PoseDragao(pitch: -38, asa: 25, dobra: .75f, pescoco: 10, cauda: .2f, fase: 0),
                new PoseDragao(pitch: -38, asa: 20, dobra: .75f, pescoco: 10, cauda: .2f, fase: 1),
                new PoseDragao(pitch: -38, asa: 25, dobra: .75f, pescoco: 10, cauda: .2f, fase: 2),
                new PoseDragao(pitch: -38, asa: 30, dobra: .75f, pescoco: 10, cauda: .2f, fase: 3)
            },
            ["subida"] = new[]
            {
                new PoseDragao(pitch: 28, asa: 80, bob: -1, pescoco: -10, cauda: -.3f, fase: 0),
                new PoseDragao(pitch: 28, asa: 20, bob: 0, pescoco: -10, cauda: -.3f, fase: 1),
                new PoseDragao(pitch: 28, asa: -60, bob: 1, pescoco: -10, cauda: -.3f, fase: 2),
                new PoseDragao(pitch: 28, asa: 10, bob: 0, pescoco: -10, cauda: -.3f, fase: 3)
            },
            ["planar"] = new[]
            {
                new PoseDragao(pitch: -4, asa: 8, cauda: .1f, fase: 0), new PoseDragao(pitch: -4, asa: 12, cauda: -.1f, fase: 1)
            },
            ["dormindo"] = new[]
            {
                new PoseDragao(asa: -25, dobra: 1, pescoco: 38, patas: 1, cauda: .5f, bob: 3, fase: 0),
                new PoseDragao(asa: -25, dobra: 1, pescoco: 38, patas: 1, cauda: .5f, bob: 3.5f, fase: 1)
            },
            ["pairar"] = new[]
            {
                new PoseDragao(pitch: 42, asa: 70, patas: 1, pescoco: -28, cauda: -.5f, bob: -1, fase: 0),
                new PoseDragao(pitch: 42, asa: 10, patas: 1, pescoco: -28, cauda: -.5f, bob: 0, fase: 1),
                new PoseDragao(pitch: 42, asa: -50, patas: 1, pescoco: -28, cauda: -.5f, bob: 1, fase: 2),
                new PoseDragao(pitch: 42, asa: 15, patas: 1, pescoco: -28, cauda: -.5f, bob: 0, fase: 3)
            },
        };
    }

    /// <summary>Desenha dragões detalhados em pixel art (esqueleto, sombra, escamas, asas articuladas).</summary>
    public static class PintorDragao
    {
        public const int W = 256, H = 150;
        const float CX = 110, CY = 86;

        static int Cor(int r, int g, int b) => (r << 24) | (g << 16) | (b << 8) | 255;
        static readonly int OUT = Cor(18, 10, 14);
        static readonly int[] FOGO = { Cor(170, 30, 15), Cor(235, 85, 20), Cor(255, 160, 40), Cor(255, 225, 110), Cor(255, 252, 220) };
        static readonly int FUMACA = Cor(90, 85, 90);

        public static float FatorEstagio(Estagio e)
        {
            switch (e)
            {
                case Estagio.Filhote: return .55f;
                case Estagio.Jovem: return .78f;
                case Estagio.Anciao: return 1.12f;
                default: return 1f;
            }
        }

        static int Hsv(float h, float s, float v)
        {
            h -= Mathf.Floor(h);
            Color c = Color.HSVToRGB(h, Mathf.Clamp01(s), Mathf.Clamp01(v));
            return Cor((int)(c.r * 255), (int)(c.g * 255), (int)(c.b * 255));
        }

        class Paleta
        {
            public int corpo, sombra, luz, escama, barriga, barriga2, padrao, asa, asa2, asaEsc, osso, chifre, chifre2, olho, dente, boca, brilhoPeito;
            public Paleta(GenesDragao g)
            {
                float s = .25f + .6f * g[GenesDragao.SATURACAO], v = .28f + .58f * g[GenesDragao.BRILHO];
                float h = g[GenesDragao.COR_CORPO], ha = g[GenesDragao.COR_ASA];
                corpo = Hsv(h, s, v); sombra = Hsv(h, Mathf.Min(1, s * 1.1f), v * .62f); luz = Hsv(h, s * .75f, v + .2f);
                escama = Hsv(h, s * 1.05f, v * .8f);
                barriga = Hsv(h + .07f, s * .45f, v + .32f); barriga2 = Hsv(h + .07f, s * .55f, v + .15f);
                padrao = Hsv(h + .5f, s, Mathf.Max(.14f, v - .12f));
                asa = Hsv(ha, .35f + .5f * g[GenesDragao.SATURACAO], .32f + .5f * g[GenesDragao.BRILHO]);
                asa2 = Hsv(ha, .3f + .45f * g[GenesDragao.SATURACAO], .5f + .48f * g[GenesDragao.BRILHO]);
                asaEsc = Hsv(ha, .4f + .5f * g[GenesDragao.SATURACAO], .2f + .35f * g[GenesDragao.BRILHO]);
                osso = Hsv(h, s, v * .45f);
                chifre = Hsv(.11f, .18f, .88f - .3f * g[GenesDragao.BRILHO]); chifre2 = Hsv(.1f, .22f, .6f - .2f * g[GenesDragao.BRILHO]);
                olho = Hsv(g[GenesDragao.COR_OLHO], .85f, 1); dente = Cor(245, 240, 225); boca = Cor(90, 20, 25);
                brilhoPeito = Cor(255, 150, 40);
            }
        }

        // ---------------- rasterizador (igual ao Python) ----------------
        class Tela
        {
            public readonly int[] px = new int[W * H]; // 0 = vazio

            public void Ponto(int x, int y, int c, int[] soEm = null)
            {
                if (x < 0 || y < 0 || x >= W || y >= H) return;
                int i = y * W + x;
                if (soEm != null && Array.IndexOf(soEm, px[i]) < 0) return;
                px[i] = c;
            }

            public void Poly(List<Vector2> pts, int c, int[] soEm = null, bool borda = true)
            {
                int n = pts.Count;
                if (n < 3) return;
                float minY = float.MaxValue, maxY = float.MinValue;
                foreach (var p in pts) { if (p.y < minY) minY = p.y; if (p.y > maxY) maxY = p.y; }
                int y0 = Math.Max(0, Mathf.FloorToInt(minY)), y1 = Math.Min(H - 1, Mathf.CeilToInt(maxY));
                var xs = new List<float>();
                for (int y = y0; y <= y1; y++)
                {
                    float sy = y + .5f;
                    xs.Clear();
                    for (int i = 0; i < n; i++)
                    {
                        Vector2 a = pts[i], b = pts[(i + 1) % n];
                        if ((a.y <= sy && sy < b.y) || (b.y <= sy && sy < a.y))
                            xs.Add(a.x + (sy - a.y) / (b.y - a.y) * (b.x - a.x));
                    }
                    xs.Sort();
                    for (int k = 0; k + 1 < xs.Count; k += 2)
                        for (int x = Mathf.CeilToInt(xs[k] - .5f); x <= Mathf.FloorToInt(xs[k + 1] - .5f); x++) Ponto(x, y, c, soEm);
                }
                if (borda) for (int i = 0; i < n; i++) Linha(pts[i], pts[(i + 1) % n], c, soEm);
            }

            public void Linha(Vector2 a, Vector2 b, int c, int[] soEm = null)
            {
                int x0 = Mathf.RoundToInt(a.x), y0 = Mathf.RoundToInt(a.y), x1 = Mathf.RoundToInt(b.x), y1 = Mathf.RoundToInt(b.y);
                int dx = Math.Abs(x1 - x0), dy = -Math.Abs(y1 - y0), sx = x0 < x1 ? 1 : -1, sy = y0 < y1 ? 1 : -1, err = dx + dy;
                for (int guarda = 0; guarda < 2000; guarda++)
                {
                    Ponto(x0, y0, c, soEm);
                    if (x0 == x1 && y0 == y1) break;
                    int e2 = 2 * err;
                    if (e2 >= dy) { err += dy; x0 += sx; }
                    if (e2 <= dx) { err += dx; y0 += sy; }
                }
            }

            public void LinhaGrossa(Vector2 a, Vector2 b, float larg, int c, int[] soEm = null)
            {
                float ang = Mathf.Atan2(b.y - a.y, b.x - a.x) + Mathf.PI / 2;
                var o = new Vector2(Mathf.Cos(ang) * larg / 2, Mathf.Sin(ang) * larg / 2);
                Poly(new List<Vector2> { a + o, b + o, b - o, a - o }, c, soEm);
            }

            public void Contorno(int[] ignorar)
            {
                var copia = (int[])px.Clone();
                for (int y = 0; y < H; y++)
                    for (int x = 0; x < W; x++)
                    {
                        if (copia[y * W + x] != 0) continue;
                        if (Viz(copia, x + 1, y, ignorar) || Viz(copia, x - 1, y, ignorar) || Viz(copia, x, y + 1, ignorar) || Viz(copia, x, y - 1, ignorar))
                            px[y * W + x] = OUT;
                    }
            }

            static bool Viz(int[] c, int x, int y, int[] ignorar)
            {
                if (x < 0 || y < 0 || x >= W || y >= H) return false;
                int p = c[y * W + x];
                return p != 0 && Array.IndexOf(ignorar, p) < 0;
            }
        }

        // ---------------- geometria ----------------
        static Vector2 Rot(Vector2 p, float ang, Vector2 o)
        {
            float c = Mathf.Cos(ang), s = Mathf.Sin(ang), x = p.x - o.x, y = p.y - o.y;
            return new Vector2(o.x + x * c - y * s, o.y + x * s + y * c);
        }
        static Vector2 Rot(Vector2 p, float ang) => Rot(p, ang, Vector2.zero);
        static Vector2 V(float x, float y) => new Vector2(x, y);

        static List<Vector2> Elipse(float cx, float cy, float rx, float ry, int n = 22)
        {
            var l = new List<Vector2>(n);
            for (int i = 0; i < n; i++) l.Add(V(cx + rx * Mathf.Cos(2 * Mathf.PI * i / n), cy + ry * Mathf.Sin(2 * Mathf.PI * i / n)));
            return l;
        }

        static List<Vector2> Curva(Vector2 p0, Vector2 p1, Vector2 p2, int n)
        {
            var l = new List<Vector2>(n + 1);
            for (int i = 0; i <= n; i++)
            {
                float t = i / (float)n, u = 1 - t;
                l.Add(V(u * u * p0.x + 2 * u * t * p1.x + t * t * p2.x, u * u * p0.y + 2 * u * t * p1.y + t * t * p2.y));
            }
            return l;
        }

        static List<Vector2> Tubo(List<Vector2> esp, float w0, float w1)
        {
            int n = esp.Count;
            var esq = new List<Vector2>(); var dir = new List<Vector2>();
            for (int i = 0; i < n; i++)
            {
                Vector2 a = esp[Math.Max(0, i - 1)], b = esp[Math.Min(n - 1, i + 1)], p = esp[i];
                float ang = Mathf.Atan2(b.y - a.y, b.x - a.x) + Mathf.PI / 2, w = (w0 + (w1 - w0) * i / (n - 1)) / 2;
                esq.Add(V(p.x + Mathf.Cos(ang) * w, p.y + Mathf.Sin(ang) * w));
                dir.Add(V(p.x - Mathf.Cos(ang) * w, p.y - Mathf.Sin(ang) * w));
            }
            dir.Reverse();
            esq.AddRange(dir);
            return esq;
        }

        // ---------------- desenho principal ----------------
        public static int[] Desenhar(GenesDragao g, Estagio estagio, PoseDragao p, Montaria montaria)
        {
            var c = new Paleta(g);
            var t = new Tela();
            float s = (.75f + .5f * g[GenesDragao.TAMANHO]) * FatorEstagio(estagio) * 1.45f;
            float pitch = -p.pitch * Mathf.Deg2Rad, bob = p.bob * s;
            Func<Vector2, Vector2> T = q => { var r = Rot(q, pitch); return V(CX + r.x, CY + bob + r.y); };
            Func<List<Vector2>, List<Vector2>> TL = l => { var o = new List<Vector2>(l.Count); foreach (var q in l) o.Add(T(q)); return o; };
            int[] CORPO = { c.corpo };
            int[] CORPOS = { c.corpo, c.luz, c.sombra };

            float bw = (9.5f + 6 * g[GenesDragao.CORPO_LONGO]) * s;
            float bh = (6.8f - 2.2f * g[GenesDragao.CORPO_LONGO]) * s;
            float ws = (15 + 22 * g[GenesDragao.ASA]) * s;
            float af = .6f + .9f * g[GenesDragao.ASA_FORMA];

            Action<bool> Asa = longe =>
            {
                var ombro = V(bw * .15f + (longe ? 2.5f * s : 0), -bh * .75f - (longe ? 1.2f * s : 0));
                float angAsa = p.asa + (longe ? 6 : 0), dob = p.dobra;
                float alfa = (170 - angAsa) * Mathf.Deg2Rad;
                float la = ws * .46f, lf = ws * .42f * (1 - .45f * dob);
                var cot = V(ombro.x + la * Mathf.Cos(alfa), ombro.y - la * Mathf.Sin(alfa));
                float a2 = alfa - (55 - 40 * dob) * Mathf.Deg2Rad * (angAsa > -20 ? 1 : -.4f);
                var pul = V(cot.x + lf * Mathf.Cos(a2), cot.y - lf * Mathf.Sin(a2));
                float[,] dd = { { -12, .8f }, { 16, .72f }, { 44, .62f }, { 72, .5f } };
                var dedos = new List<Vector2>();
                for (int k = 0; k < 4; k++)
                {
                    float b = a2 + dd[k, 0] * Mathf.Deg2Rad * af + 35 * dob * Mathf.Deg2Rad;
                    float L = ws * dd[k, 1] * (1 - .55f * dob);
                    dedos.Add(V(pul.x + L * Mathf.Cos(b + Mathf.PI * .55f), pul.y - L * Mathf.Sin(b + Mathf.PI * .55f)));
                }
                var raiz = V(-bw * .35f, -bh * .35f);
                var cont = new List<Vector2> { ombro, cot, pul };
                for (int k = 0; k < 4; k++)
                {
                    var d = dedos[k];
                    cont.Add(d);
                    var prox = k + 1 < 4 ? dedos[k + 1] : raiz;
                    var m = (d + prox) / 2;
                    cont.Add(m + (pul - m) * .18f);
                }
                cont.Add(raiz);
                int mem = longe ? c.asaEsc : c.asa, mem2 = longe ? c.asa : c.asa2, osso = longe ? OUT : c.osso;
                t.Poly(TL(cont), mem);
                t.Poly(TL(new List<Vector2> { pul, dedos[1], dedos[2], raiz, ombro }), mem2, new[] { mem });
                foreach (var d in dedos) t.Linha(T(pul), T(d), osso);
                t.LinhaGrossa(T(ombro), T(cot), Mathf.Max(1.5f, 2.2f * s), osso);
                t.LinhaGrossa(T(cot), T(pul), Mathf.Max(1.2f, 1.8f * s), osso);
                t.Linha(T(pul), T(V(pul.x + 1.5f * s * Mathf.Cos(a2 + .6f), pul.y - 1.5f * s * Mathf.Sin(a2 + .6f))), c.chifre);
            };

            // 1) asa de trás
            Asa(true);

            // 2) cauda
            float tl = (7 + 22 * g[GenesDragao.CAUDA]) * s;
            float ondula = p.cauda + .25f * Mathf.Sin(p.fase * 1.1f);
            var espCauda = Curva(V(-bw * .7f, -bh * .1f), V(-bw - tl * .45f, -bh * .3f - ondula * tl * .3f), V(-bw - tl, bh * .2f + ondula * tl * .35f), 10);
            t.Poly(TL(Tubo(espCauda, bh * 1.1f, 1.2f * s)), c.corpo);
            {
                var ponta = espCauda[10]; var antes = espCauda[9];
                float ang = Mathf.Atan2(ponta.y - antes.y, ponta.x - antes.x);
                t.Poly(TL(new List<Vector2> { ponta, Rot(V(ponta.x + 5 * s, ponta.y - 3 * s), ang, ponta),
                    Rot(V(ponta.x + 7 * s, ponta.y), ang, ponta), Rot(V(ponta.x + 5 * s, ponta.y + 3 * s), ang, ponta) }), c.asa);
            }

            // 3) patas de longe
            Action<float, float, float, bool> Pata = (x, y, tam, longe) =>
            {
                float ext = p.patas;
                var coxa = V(x, y);
                var joelho = V(x + (-3 + ext) * tam, y + (3 + 2 * ext) * tam);
                var pe = V(joelho.x + (-4 + 4 * ext) * tam, joelho.y + (1 + 3 * ext) * tam);
                int cor = longe ? c.sombra : c.corpo;
                t.Poly(TL(Elipse(x, y, 3.2f * tam, 2.4f * tam)), cor);
                t.LinhaGrossa(T(coxa), T(joelho), 2.4f * tam, cor);
                t.LinhaGrossa(T(joelho), T(pe), 1.8f * tam, cor);
                for (int k = -1; k <= 1; k++) t.Linha(T(pe), T(V(pe.x + (1.5f + .8f * ext) * tam, pe.y + k * tam + .8f * ext * tam)), c.chifre);
            };
            Pata(-bw * .4f + 2 * s, bh * .45f, s, true);
            Pata(bw * .55f + 2 * s, bh * .5f, s * .75f, true);

            // 4) corpo com volume
            t.Poly(TL(Elipse(0, 0, bw, bh)), c.corpo);
            t.Poly(TL(Elipse(bw * .45f, bh * .05f, bw * .5f, bh * 1.05f)), c.corpo);
            t.Poly(TL(Elipse(-bw * .5f, 0, bw * .5f, bh * .95f)), c.corpo);
            t.Poly(TL(Elipse(0, bh * .55f, bw * 1.1f, bh * .6f)), c.sombra, CORPO);
            t.Poly(TL(Elipse(bw * .05f, bh * .55f, bw * .8f, bh * .42f)), c.barriga, new[] { c.sombra, c.corpo });
            for (int k = -4; k < 6; k++)
            {
                float x = bw * .11f * k * 1.6f;
                t.Linha(T(V(x, bh * .25f)), T(V(x - s, bh * 1.1f)), c.barriga2, new[] { c.barriga });
            }
            t.Poly(TL(Elipse(-bw * .05f, -bh * .5f, bw * .75f, bh * .3f)), c.luz, CORPO);

            float pd = g[GenesDragao.PADRAO];
            if (pd > .33f && pd < .66f)
            {
                for (int k = 0; k < 5; k++)
                {
                    float x = -bw * .8f + k * bw * .4f;
                    t.LinhaGrossa(T(V(x, -bh * .95f)), T(V(x - 2 * s, bh * .1f)), Mathf.Max(1, 1.3f * s), c.padrao, CORPOS);
                }
            }
            else if (pd >= .66f)
            {
                var r = new System.Random((int)(pd * 1e6f));
                for (int k = 0; k < 8; k++)
                {
                    float x = ((float)r.NextDouble() - .55f) * bw * 1.6f, y = ((float)r.NextDouble() - .75f) * bh * 1.1f;
                    t.Poly(TL(Elipse(x, y, 1.3f * s, s, 8)), c.padrao, CORPOS);
                }
            }
            if (p.peito > 0)
                t.Poly(TL(Elipse(bw * .55f, bh * .2f, bw * .35f * p.peito + 1, bh * .55f * p.peito + 1)), c.brilhoPeito,
                       new[] { c.corpo, c.barriga, c.sombra, c.luz, c.barriga2 });

            // 5) patas de perto
            Pata(-bw * .4f, bh * .55f, s * 1.05f, false);
            Pata(bw * .55f, bh * .6f, s * .8f, false);

            // 6) pescoço
            float nl = (6 + 15 * g[GenesDragao.PESCOCO]) * s;
            var ombroP = V(bw * .8f, -bh * .35f);
            float angP = (-52 + p.pescoco + p.pitch * .5f) * Mathf.Deg2Rad;
            var cabecaBase = V(ombroP.x + nl * Mathf.Cos(angP), ombroP.y + nl * Mathf.Sin(angP));
            var espPesc = Curva(ombroP, V(ombroP.x + nl * .55f, ombroP.y - nl * .05f), cabecaBase, 8);
            t.Poly(TL(Tubo(espPesc, bh * 1.25f, 3.6f * s)), c.corpo);
            for (int i = 1; i < 8; i++)
            {
                Vector2 a = espPesc[i - 1], b = espPesc[i + 1], q = espPesc[i];
                float ang = Mathf.Atan2(b.y - a.y, b.x - a.x) + Mathf.PI / 2;
                float w = (bh * 1.25f + (3.6f * s - bh * 1.25f) * i / 8f) / 2;
                t.Linha(T(V(q.x + Mathf.Cos(ang) * w * .9f, q.y + Mathf.Sin(ang) * w * .9f)),
                        T(V(q.x + Mathf.Cos(ang) * w * .3f, q.y + Mathf.Sin(ang) * w * .3f)), c.barriga2, CORPO);
            }
            if (p.peito > .3f) t.LinhaGrossa(T(espPesc[2]), T(espPesc[7]), 1.5f * s, c.brilhoPeito, CORPO);

            // espinhos
            float esp = g[GenesDragao.ESPINHOS];
            if (esp > .3f)
            {
                var trilha = new List<Vector2>();
                for (int i = 10; i >= 5; i--) trilha.Add(espCauda[i]);
                trilha.Add(V(-bw * .4f, -bh * .95f)); trilha.Add(V(0, -bh)); trilha.Add(V(bw * .4f, -bh * .95f));
                for (int i = 1; i <= 6; i++) trilha.Add(espPesc[i]);
                for (int i = 0; i < trilha.Count; i++)
                {
                    var q = trilha[i];
                    float alt = (1.5f + 3 * esp) * s * (i < 6 ? .6f : 1f);
                    t.Poly(TL(new List<Vector2> { V(q.x - 1.2f * s, q.y - bh * .25f), V(q.x - .4f * s, q.y - bh * .25f - alt), V(q.x + 1.2f * s, q.y - bh * .25f) }), c.luz);
                }
            }

            // 7) cabeça
            float fl = (5 + 8 * g[GenesDragao.FOCINHO]) * s;
            float angC = angP + 62 * Mathf.Deg2Rad;
            Func<Vector2, Vector2> C = q => cabecaBase + Rot(q, angC);
            Func<List<Vector2>, List<Vector2>> CL = l => { var o = new List<Vector2>(l.Count); foreach (var q in l) o.Add(T(C(q))); return o; };
            float mand = 30 * p.boca * Mathf.Deg2Rad;
            var dobradica = V(-s, .6f * s);

            int nch = Mathf.RoundToInt(g[GenesDragao.CHIFRES] * 3);
            float hl = (2.5f + 8 * g[GenesDragao.CHIFRE_LEN]) * s;
            for (int k = 0; k < nch; k++)
            {
                var b0 = V(-2.5f * s + k * 1.6f * s, -2.4f * s);
                var m = V(b0.x - hl * .55f, b0.y - hl * .55f);
                var e = V(b0.x - hl * 1.05f, b0.y - hl * .45f);
                t.Poly(CL(new List<Vector2> { b0, m, e, V(m.x + 1.2f * s, m.y + .6f * s), V(b0.x + 1.6f * s, b0.y + .4f * s) }), c.chifre);
                t.Linha(T(C(m)), T(C(e)), c.chifre2);
            }
            var mandPts = new List<Vector2> { V(-s, .6f * s), V(fl * .85f, .9f * s), V(fl * .8f, 2f * s), V(fl * .2f, 2.4f * s), V(-1.5f * s, 1.8f * s) };
            for (int i = 0; i < mandPts.Count; i++) mandPts[i] = Rot(mandPts[i], mand, dobradica);
            if (p.boca > .2f) t.Poly(CL(new List<Vector2> { dobradica, V(fl * .9f, .2f * s), mandPts[1] }), c.boca);
            t.Poly(CL(mandPts), c.sombra);
            t.Poly(CL(new List<Vector2> { V(-3 * s, -2.6f * s), V(fl * .35f, -2.9f * s), V(fl * .75f, -1.8f * s), V(fl, -.6f * s),
                V(fl * 1.02f, .4f * s), V(fl * .5f, .9f * s), V(-s, s), V(-3.2f * s, .4f * s) }), c.corpo);
            t.Poly(CL(new List<Vector2> { V(-2.5f * s, -2.4f * s), V(fl * .4f, -2.6f * s), V(fl * .6f, -1.6f * s), V(-s, -1.3f * s) }), c.luz, CORPO);
            t.Linha(T(C(V(fl * .15f, -2.3f * s))), T(C(V(fl * .55f, -2.1f * s))), c.sombra);
            PontoV(t, T(C(V(fl * .9f, -.5f * s))), c.sombra);
            t.Poly(CL(new List<Vector2> { V(fl * .25f, -1.7f * s), V(fl * .45f, -1.6f * s), V(fl * .42f, -.9f * s), V(fl * .25f, -s) }), c.olho);
            PontoV(t, T(C(V(fl * .3f, -1.5f * s))), Cor(255, 255, 255));
            if (p.boca > .3f)
                for (int k = 1; k < 5; k++)
                {
                    float x = fl * (.2f + .17f * k);
                    PontoV(t, T(C(V(x, .8f * s))), c.dente);
                    PontoV(t, T(C(Rot(V(x, 1.1f * s), mand, dobradica))), c.dente);
                }

            // 8) montador(a)
            if (montaria != Montaria.Nenhuma)
                Cavaleiro(t, T, V(-bw * .05f, -bh * 1.05f), montaria, p, s, T(C(V(fl * .3f, 0))));

            // 9) asa da frente
            Asa(false);

            // 10) fogo
            if (p.fogo > 0)
            {
                var r = new System.Random(Mathf.RoundToInt(p.fase * 12f) * 31 + 7); // cada quadro intermediário tem chamas diferentes
                var bocaPt = C(V(fl * 1.05f, .7f * s));
                float dirc = angC - 8 * Mathf.Deg2Rad;
                float L = (26 + 34 * p.fogo) * Mathf.Max(.65f, s * .8f) * p.fogo;
                float[,] cam = { { 1f, 1f }, { .78f, .95f }, { .55f, .85f }, { .32f, .7f }, { .14f, .45f } };
                for (int ci = 0; ci < 5; ci++)
                {
                    float larg = cam[ci, 0], comp = cam[ci, 1];
                    var pts = new List<Vector2> { V(0, 0) };
                    for (int k = 1; k <= 8; k++) { float d = L * comp * k / 8; pts.Add(V(d, -(1.5f + d * .17f) * larg * (1 + .2f * (float)r.NextDouble()))); }
                    pts.Add(V(L * comp + 4 * (float)r.NextDouble(), 0));
                    for (int k = 8; k >= 1; k--) { float d = L * comp * k / 8; pts.Add(V(d, (1.5f + d * .17f) * larg * (1 + .2f * (float)r.NextDouble()))); }
                    var fp = new List<Vector2>(pts.Count);
                    foreach (var q in pts) fp.Add(T(bocaPt + Rot(q, dirc)));
                    t.Poly(fp, FOGO[ci]);
                }
                int brasas = (int)(10 * p.fogo);
                for (int k = 0; k < brasas; k++)
                {
                    float d = L * (.5f + .6f * (float)r.NextDouble()), off = ((float)r.NextDouble() - .5f) * d * .7f;
                    var q = bocaPt + Rot(V(d, off), dirc);
                    int cor = d > L * .95f ? FUMACA : FOGO[1 + r.Next(3)];
                    t.Poly(TL(Elipse(q.x, q.y, 1.2f, 1.2f, 6)), cor);
                }
            }

            // estilo do WorldBox (config estilo_desenho = pixel): pixels grandes, poucas cores, contorno grosso
            if (PIXEL > 1) return Pixelizar(t.px);

            // escamas
            for (int y = 0; y < H; y++)
                for (int x = 0; x < W; x++)
                {
                    int i = y * W + x;
                    if (y % 3 != 0 || (x + (y / 3) % 2 * 2) % 4 != 0) continue;
                    if (t.px[i] == c.corpo) t.px[i] = c.escama;
                    else if (t.px[i] == c.luz) t.px[i] = c.corpo;
                }

            var ign = new int[FOGO.Length + 1];
            FOGO.CopyTo(ign, 0); ign[FOGO.Length] = FUMACA;
            t.Contorno(ign);
            return t.px;
        }

        // ---------------- estilo pixel do WorldBox ----------------
        // 1 = desenho detalhado (antigo). 3 = cada "pixel" do dragão vale 3x3 pontos: parecido com os bonecos do jogo.
        public static int PIXEL = 3;

        /// <summary>
        /// Transforma o desenho detalhado em pixel art no estilo do WorldBox:
        /// - cada bloco PIXEL x PIXEL vira UMA cor (a que mais aparece no bloco, sem misturar: as cores continuam as da paleta);
        /// - bloco quase vazio fica vazio (linhas finas não engordam);
        /// - contorno escuro grosso (1 pixel grande) em volta de tudo, menos do fogo e da fumaça.
        /// O tamanho da tela não muda: o tamanho do dragão no jogo continua o mesmo.
        /// </summary>
        static int[] Pixelizar(int[] px)
        {
            int F = PIXEL, bw = (W + F - 1) / F, bh = (H + F - 1) / F;
            var bloco = new int[bw * bh];
            var cores = new int[F * F];
            var votos = new int[F * F];
            for (int by = 0; by < bh; by++)
                for (int bx = 0; bx < bw; bx++)
                {
                    int n = 0, cheios = 0, total = 0;
                    for (int y = by * F; y < Math.Min(H, by * F + F); y++)
                        for (int x = bx * F; x < Math.Min(W, bx * F + F); x++)
                        {
                            total++;
                            int c = px[y * W + x];
                            if (c == 0) continue;
                            cheios++;
                            int k = 0;
                            while (k < n && cores[k] != c) k++;
                            if (k == n) { cores[n] = c; votos[n] = 0; n++; }
                            votos[k]++;
                        }
                    if (cheios * 10 < total * 4) continue; // menos de 40% cheio: vazio
                    int melhor = 0;
                    for (int k = 1; k < n; k++) if (votos[k] > votos[melhor]) melhor = k;
                    bloco[by * bw + bx] = cores[melhor];
                }
            // contorno grosso: bloco vazio encostado em bloco do dragão (o fogo não ganha contorno)
            var saida = (int[])bloco.Clone();
            for (int by = 0; by < bh; by++)
                for (int bx = 0; bx < bw; bx++)
                {
                    if (bloco[by * bw + bx] != 0) continue;
                    bool encosta = false;
                    for (int d = 0; d < 4 && !encosta; d++)
                    {
                        int x = bx + (d == 0 ? 1 : d == 1 ? -1 : 0), y = by + (d == 2 ? 1 : d == 3 ? -1 : 0);
                        if (x < 0 || y < 0 || x >= bw || y >= bh) continue;
                        int v = bloco[y * bw + x];
                        encosta = v != 0 && v != FUMACA && Array.IndexOf(FOGO, v) < 0;
                    }
                    if (encosta) saida[by * bw + bx] = OUT;
                }
            // volta para a tela no tamanho original (cada bloco pinta F x F pontos)
            var res = new int[W * H];
            for (int y = 0; y < H; y++)
                for (int x = 0; x < W; x++)
                    res[y * W + x] = saida[(y / F) * bw + (x / F)];
            return res;
        }

        static void PontoV(Tela t, Vector2 v, int c) => t.Ponto(Mathf.RoundToInt(v.x), Mathf.RoundToInt(v.y), c);

        static void Cavaleiro(Tela t, Func<Vector2, Vector2> T, Vector2 b, Montaria tipo, PoseDragao p, float s, Vector2 maoAlvo)
        {
            int CAB = Cor(244, 244, 248), CAB2 = Cor(200, 200, 214), PELE = Cor(240, 200, 160), OURO = Cor(225, 175, 35), OURO2 = Cor(170, 120, 20);
            int CAPA = Cor(130, 18, 24), CAPA2 = Cor(85, 10, 16), ESC = Cor(34, 30, 38), ESC2 = Cor(62, 56, 70);
            float e = Mathf.Max(.8f, Mathf.Min(1.1f, s * .75f));
            Func<float, float, Vector2> Q = (x, y) => T(V(b.x + x * e, b.y + y * e));
            Func<float, float, float, float, List<Vector2>> R = (x0, y0, x1, y1) => new List<Vector2> { Q(x0, y0), Q(x1, y0), Q(x1, y1), Q(x0, y1) };
            Func<float[], List<Vector2>> P = xy => { var l = new List<Vector2>(); for (int i = 0; i + 1 < xy.Length; i += 2) l.Add(Q(xy[i], xy[i + 1])); return l; };
            float vento = 1.5f * Mathf.Sin(p.fase * 1.3f);
            bool mulher = tipo == Montaria.Montadora;

            t.Poly(R(-4, -1, 5, 1.5f), ESC); t.Poly(R(-4.5f, 1, 5.5f, 2), OURO);
            t.Poly(P(new[] { -1f, -11, 1, -11, -3, -5, -9, -3 + vento, -12, -6 + vento, -7, -9 }), CAPA);
            t.Poly(P(new[] { -1f, -10, -6, -6 + vento * .5f, -9, -5 + vento }), CAPA2);
            t.Poly(R(0, -3, 3, 1), ESC); t.Poly(R(1, 1, 3, 4), ESC2);
            if (mulher)
            {
                t.Poly(P(new[] { -1f, -11, 3, -11, 4, -3, -1.5f, -3 }), CAPA);
                t.Linha(Q(.5f, -9), Q(2.5f, -4), OURO);
            }
            else
            {
                t.Poly(P(new[] { -1.5f, -11, 3, -11, 3.5f, -3, -1.5f, -3 }), ESC);
                t.Poly(R(-1, -11, 3, -9.5f), ESC2);
                t.Linha(Q(1, -9), Q(1, -4), CAPA);
            }
            var mao = Q(6, -6);
            t.LinhaGrossa(Q(2, -9), mao, 1.4f * e, mulher ? CAPA : ESC);
            t.Linha(mao, maoAlvo, OURO2);
            t.Poly(R(0, -16, 3.5f, -11), PELE);
            PontoV(t, Q(2.6f, -14), OUT);
            t.Poly(R(-.5f, -17, 3.5f, -15.5f), CAB);
            if (mulher)
            {
                t.Poly(P(new[] { -.5f, -16, -1, -16, -5, -9 + vento * .6f, -3.5f, -8 + vento * .6f, .3f, -13 }), CAB);
                t.Linha(Q(-1, -15), Q(-4, -9.5f + vento * .6f), CAB2);
                PontoV(t, Q(1.5f, -17.6f), OURO);
                t.Linha(Q(.2f, -17), Q(3, -17), OURO);
            }
            else
            {
                t.Poly(P(new[] { -.5f, -16.5f, -3, -14 + vento * .4f, -1, -13 }), CAB);
                t.Poly(R(0, -18.5f, 3.5f, -17), OURO);
                PontoV(t, Q(0, -19.3f), OURO); PontoV(t, Q(1.6f, -19.3f), OURO); PontoV(t, Q(3.2f, -19.3f), OURO);
            }
        }

        // ---------------- sprites do Unity (com cache) ----------------
        static readonly Dictionary<string, Sprite> _cache = new Dictionary<string, Sprite>();

        public static Sprite CriarSprite(long id, GenesDragao g, Estagio e, string anim, int quadro, Montaria m, Sprite referencia, bool virar, float escala)
        {
            string chave = id + "|" + (int)e + "|" + anim + "|" + quadro + "|" + (int)m;
            if (_cache.TryGetValue(chave, out Sprite pronto) && pronto != null) return pronto;
            PoseDragao[] seq = Animacoes.Todas[anim];
            int[] px = Desenhar(g, e, seq[quadro % seq.Length], m);
            var cores = new Color32[W * H];
            for (int y = 0; y < H; y++)
                for (int x = 0; x < W; x++)
                {
                    int v = px[y * W + (virar ? W - 1 - x : x)];
                    // Unity: a textura começa embaixo
                    cores[(H - 1 - y) * W + x] = v == 0 ? new Color32(0, 0, 0, 0)
                        : new Color32((byte)(v >> 24), (byte)(v >> 16), (byte)(v >> 8), 255);
                }
            // mesmo tamanho do dragão original: mede o nosso dragão ADULTO (planar, sem cavaleiro)
            // e ajusta para ter a mesma largura do sprite original. Filhotes ficam menores naturalmente.
            int[] caixa = Caixa(id, g);
            float nossaLarg = caixa[2] - caixa[0] + 1, nossaAlt = caixa[3] - caixa[1] + 1;
            float ppu = 100f;
            var pivo = new Vector2(CX / W, 1f - CY / H);
            if (referencia != null)
            {
                // parte DESENHADA do dragão original (sem a borda transparente), em pixels da imagem dele
                float[] orig = MedirOriginal(referencia);
                float oLarg = Mathf.Max(1f, orig[2] - orig[0]), oAlt = Mathf.Max(1f, orig[3] - orig[1]);
                ppu = referencia.pixelsPerUnit * nossaLarg / (oLarg * Mathf.Max(.1f, escala));
                // ponto de apoio: mesma posição relativa ao desenho do original
                float rx = (referencia.pivot.x - orig[0]) / oLarg, ry = (referencia.pivot.y - orig[1]) / oAlt;
                float baseUnity = H - 1 - caixa[3]; // y de baixo da caixa, contado de baixo para cima
                pivo = new Vector2((caixa[0] + rx * nossaLarg) / W, (baseUnity + ry * nossaAlt) / H);
                if (!_logouTamanho)
                {
                    _logouTamanho = true;
                    ModClass.Info(string.Format(System.Globalization.CultureInfo.InvariantCulture,
                        "Tamanho: original rect={0}x{1} desenho={2}x{3} ppu={4}; nosso desenho={5}x{6} -> ppu={7} escala={8}",
                        referencia.rect.width, referencia.rect.height, oLarg, oAlt, referencia.pixelsPerUnit, nossaLarg, nossaAlt, ppu, escala));
                }
            }
            if (virar) pivo.x = 1f - pivo.x;

            // recorta só a parte desenhada (a tela 256x150 é quase toda vazia): menos memória e menos trabalho da placa de vídeo
            int px0 = Mathf.Clamp(Mathf.RoundToInt(pivo.x * W), 0, W - 1), py0 = Mathf.Clamp(Mathf.RoundToInt(pivo.y * H), 0, H - 1);
            int bx0 = px0, by0 = py0, bx1 = px0, by1 = py0; // a caixa sempre contém o ponto de apoio
            for (int y = 0; y < H; y++)
                for (int x = 0; x < W; x++)
                    if (cores[y * W + x].a != 0)
                    {
                        if (x < bx0) bx0 = x; if (x > bx1) bx1 = x;
                        if (y < by0) by0 = y; if (y > by1) by1 = y;
                    }
            int bw = bx1 - bx0 + 1, bh = by1 - by0 + 1;
            var recorte = new Color32[bw * bh];
            for (int y = 0; y < bh; y++)
                Array.Copy(cores, (by0 + y) * W + bx0, recorte, y * bw, bw);
            var tex = new Texture2D(bw, bh, TextureFormat.RGBA32, false) { filterMode = FilterMode.Point, wrapMode = TextureWrapMode.Clamp };
            tex.SetPixels32(recorte);
            tex.Apply(false, true); // true = libera a cópia na memória do jogo (fica só na placa de vídeo)
            var pivoRecorte = new Vector2((pivo.x * W - bx0) / bw, (pivo.y * H - by0) / bh);
            Sprite sp = Sprite.Create(tex, new Rect(0, 0, bw, bh), pivoRecorte, ppu);
            _cache[chave] = sp;
            return sp;
        }

        static bool _logouTamanho;
        static Sprite _medido;
        static float[] _medida;

        /// <summary>Retângulo desenhado (x0, y0, x1, y1; y de baixo para cima) do sprite original, em pixels do próprio sprite.</summary>
        static float[] MedirOriginal(Sprite s)
        {
            if (_medido == s && _medida != null) return _medida;
            _medido = s;
            _medida = new[] { 0f, 0f, s.rect.width, s.rect.height };
            RenderTexture rt = null, antes = RenderTexture.active;
            try
            {
                Texture2D t = s.texture;
                Rect tr = s.textureRect;
                Vector2 off = s.textureRectOffset;
                rt = RenderTexture.GetTemporary(t.width, t.height, 0, RenderTextureFormat.ARGB32);
                Graphics.Blit(t, rt);
                RenderTexture.active = rt;
                int w = Mathf.RoundToInt(tr.width), h = Mathf.RoundToInt(tr.height);
                var leitura = new Texture2D(w, h, TextureFormat.RGBA32, false);
                leitura.ReadPixels(new Rect(tr.x, tr.y, w, h), 0, 0);
                leitura.Apply();
                Color32[] p = leitura.GetPixels32();
                UnityEngine.Object.Destroy(leitura);
                int x0 = w, y0 = h, x1 = -1, y1 = -1;
                for (int y = 0; y < h; y++)
                    for (int x = 0; x < w; x++)
                        if (p[y * w + x].a > 25) { if (x < x0) x0 = x; if (x > x1) x1 = x; if (y < y0) y0 = y; if (y > y1) y1 = y; }
                if (x1 >= x0 && y1 >= y0)
                    _medida = new[] { off.x + x0, off.y + y0, off.x + x1 + 1, off.y + y1 + 1 };
            }
            catch (Exception e) { ModClass.Erro("Não consegui medir o dragão original, usando a imagem inteira: " + e.Message); }
            finally
            {
                RenderTexture.active = antes;
                if (rt != null) RenderTexture.ReleaseTemporary(rt);
            }
            return _medida;
        }

        /// <summary>Dragões cujos desenhos foram apagados (o PatchDragao redesenha quem estava usando eles).
        /// Não dá para perguntar "o desenho foi destruído?": a Unity só destrói no fim do quadro.</summary>
        public static readonly HashSet<long> Apagados = new HashSet<long>();
        public static bool ApagouTudo;

        public static void LimparTudo() { foreach (var s in _cache.Values) Liberar(s); _cache.Clear(); _logouTamanho = false; ApagouTudo = true; }

        /// <summary>Troca de mundo: apaga desenhos, medidas e a fila (os números dos dragões se repetem no outro mundo).</summary>
        public static void ZerarMundo() { LimparTudo(); _caixas.Clear(); _fila.Clear(); _naFila.Clear(); }

        static readonly Dictionary<long, int[]> _caixas = new Dictionary<long, int[]>();

        /// <summary>Retângulo ocupado pelo dragão adulto (minX, minY, maxX, maxY) na imagem.</summary>
        static int[] Caixa(long id, GenesDragao g)
        {
            if (_caixas.TryGetValue(id, out int[] c)) return c;
            int[] px = Desenhar(g, Estagio.Adulto, Animacoes.Todas["planar"][0], Montaria.Nenhuma);
            int x0 = W, y0 = H, x1 = 0, y1 = 0;
            for (int y = 0; y < H; y++)
                for (int x = 0; x < W; x++)
                    if (px[y * W + x] != 0) { if (x < x0) x0 = x; if (x > x1) x1 = x; if (y < y0) y0 = y; if (y > y1) y1 = y; }
            if (x1 < x0) { x0 = 0; y0 = 0; x1 = W - 1; y1 = H - 1; }
            c = new[] { x0, y0, x1, y1 };
            _caixas[id] = c;
            return c;
        }

        /// <summary>Apaga os desenhos de um dragão e libera a memória das imagens.
        /// Só precisa quando o dragão morre ou cresce: montado/desmontado e cada fase já têm desenho próprio guardado.</summary>
        public static void LimparCache(long id)
        {
            string prefixo = id + "|";
            var remover = new List<string>();
            foreach (var k in _cache.Keys) if (k.StartsWith(prefixo)) remover.Add(k);
            foreach (var k in remover) { Liberar(_cache[k]); _cache.Remove(k); }
            _caixas.Remove(id);
            if (remover.Count > 0) Apagados.Add(id);
        }

        static void Liberar(Sprite s)
        {
            if (s == null) return;
            try { UnityEngine.Object.Destroy(s.texture); UnityEngine.Object.Destroy(s); } catch { }
        }

        public static int Guardados => _cache.Count;

        /// <summary>Este quadro já está pintado? (para não pintar 18 desenhos de uma vez e travar o jogo)</summary>
        public static bool Pronto(long id, Estagio e, string anim, int quadro, Montaria m)
        {
            return _cache.TryGetValue(id + "|" + (int)e + "|" + anim + "|" + quadro + "|" + (int)m, out Sprite s) && s != null;
        }

        // ---------------- pintar com antecedência, um desenho por quadro ----------------
        struct Pedido { public long id; public GenesDragao g; public Estagio e; public string anim; public int quadro; public Montaria m; }
        static readonly Queue<Pedido> _fila = new Queue<Pedido>();
        static readonly HashSet<string> _naFila = new HashSet<string>();

        /// <summary>Coloca na fila todos os quadros de animação de um dragão (fase e montaria atuais).</summary>
        public static void Aquecer(long id, GenesDragao g, Estagio e, Montaria m)
        {
            foreach (var par in Animacoes.Todas)
                for (int q = 0; q < par.Value.Length; q++)
                {
                    string chave = id + "|" + (int)e + "|" + par.Key + "|" + q + "|" + (int)m;
                    if (_cache.ContainsKey(chave) || !_naFila.Add(chave)) continue;
                    _fila.Enqueue(new Pedido { id = id, g = g, e = e, anim = par.Key, quadro = q, m = m });
                }
        }

        /// <summary>Pinta um desenho da fila, se o quadro do jogo não estiver pesado.</summary>
        public static void ProcessarFila(Sprite referencia, bool virar, float escala)
        {
            if (_fila.Count == 0 || referencia == null) return;
            // jogo lento neste quadro: em vez de parar de vez (com o jogo sempre abaixo de 30 FPS a fila nunca andava),
            // pinta só um desenho a cada 0,3 s
            if (Time.unscaledDeltaTime > 1f / 30f)
            {
                if (Time.unscaledTime < _proximoLento) return;
                _proximoLento = Time.unscaledTime + 0.3f;
            }
            Pedido p = _fila.Dequeue();
            _naFila.Remove(p.id + "|" + (int)p.e + "|" + p.anim + "|" + p.quadro + "|" + (int)p.m);
            CriarSprite(p.id, p.g, p.e, p.anim, p.quadro, p.m, referencia, virar, escala);
        }

        public static int NaFila => _fila.Count;
        static float _proximoLento;
    }
}
