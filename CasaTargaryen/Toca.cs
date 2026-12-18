using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace CasaTargaryen
{
    /// <summary>
    /// Fosso dos Dragões: cada casa Targaryen tem uma toca perto da capital.
    /// Dragões que não estão com cavaleiro montado ficam lá em vez de voar pelo mapa.
    /// </summary>
    public static class Toca
    {
        public static int RAIO = 4;            // os dragões ficam até essa distância da toca
        const int DIST_MIN = 7, DIST_MAX = 16; // distância da toca até o centro da capital

        static readonly Dictionary<long, WorldTile> _local = new Dictionary<long, WorldTile>();
        static readonly Dictionary<long, City> _capitalUsada = new Dictionary<long, City>();
        static readonly Dictionary<long, GameObject> _visual = new Dictionary<long, GameObject>();
        static Sprite _sprite;
        static bool _avisouErro;

        /// <summary>Casa da toca deste reino (cria se ainda não existe). Null se o reino não tem capital.</summary>
        public static WorldTile Local(Kingdom k)
        {
            try
            {
                if (k == null || !k.hasCapital() || k.capital == null) return null;
                long id = k.getID();
                if (_destruidoEm.ContainsKey(id)) return null; // em ruínas
                if (_local.TryGetValue(id, out WorldTile t) && t != null && !t.is_liquid
                    && _capitalUsada.TryGetValue(id, out City c) && c == k.capital)
                    return t;

                WorldTile centro = k.capital.getTile(false);
                if (centro == null) return null;
                t = Procurar(centro) ?? centro;
                _local[id] = t;
                _capitalUsada[id] = k.capital;
                _vida[id] = VIDA_MAX;
                Desenhar(id, t);
                ModClass.Aviso("Fosso dos Dragões erguido em " + k.name + "!");
                return t;
            }
            catch (Exception e)
            {
                if (!_avisouErro) { _avisouErro = true; ModClass.Erro("Erro no Fosso dos Dragões: " + e.Message); }
                return null;
            }
        }

        // anel em volta da capital: terra firme, sem construção, na mesma ilha
        static WorldTile Procurar(WorldTile centro)
        {
            int inicio = UnityEngine.Random.Range(0, 16);
            for (int r = DIST_MIN; r <= DIST_MAX; r += 3)
                for (int i = 0; i < 16; i++)
                {
                    float ang = (inicio + i) * Mathf.PI * 2f / 16f;
                    int x = centro.x + Mathf.RoundToInt(Mathf.Cos(ang) * r);
                    int y = centro.y + Mathf.RoundToInt(Mathf.Sin(ang) * r);
                    WorldTile t = World.world.GetTile(x, y);
                    if (t == null || t.is_liquid || t.hasBuilding()) continue;
                    if (!t.isSameIsland(centro)) continue;
                    return t;
                }
            return null;
        }

        // ---------------- voo controlado pelo mod e dragões guardados ----------------
        public static float VELOCIDADE = 7f;   // casas por segundo

        static readonly Dictionary<long, Actor> _ator = new Dictionary<long, Actor>();
        static readonly Dictionary<long, WorldTile> _voo = new Dictionary<long, WorldTile>();      // dragão -> destino
        static readonly HashSet<long> _vooParaToca = new HashSet<long>();
        static readonly Dictionary<long, WorldTile> _guardado = new Dictionary<long, WorldTile>(); // dragão -> fosso
        static readonly Dictionary<long, Dragon> _componente = new Dictionary<long, Dragon>();

        static readonly Dictionary<long, WorldTile> _vaga = new Dictionary<long, WorldTile>();     // dragão -> lugar dele em volta do fosso

        // sim (config esconder_no_fosso): dragão guardado some do mapa. nao: ele fica visível, pousado em volta do fosso
        public static bool ESCONDER = true; // dragões ENTRAM no fosso (somem lá dentro) e saem pelo portão

        public static bool EstaGuardado(Actor d) => d != null && _guardado.ContainsKey(Interno.Id(d)); // Id: não trava com boneco destruído

        // cada dragão pousa num lugar próprio em volta do fosso, para não ficarem todos empilhados
        static readonly int[,] _vagas = { { 3, 0 }, { -3, 0 }, { 0, 3 }, { 0, -3 }, { 2, 2 }, { -2, 2 }, { 2, -2 }, { -2, -2 } };
        static WorldTile Vaga(long id, WorldTile toca)
        {
            if (ESCONDER) return toca; // dentro do fosso: fica no portão (sem desenho)
            if (_vaga.TryGetValue(id, out WorldTile v) && v != null) return v;
            int i = (int)(Math.Abs(id) % _vagas.GetLength(0));
            WorldTile t = World.world.GetTile(toca.x + _vagas[i, 0], toca.y + _vagas[i, 1]);
            if (t == null || t.is_liquid) t = toca; // sem terra firme ali: fica no portão
            _vaga[id] = t;
            return t;
        }
        public static bool EstaVoando(Actor d) => d != null && _voo.ContainsKey(Interno.Id(d));

        /// <summary>O mod leva o dragão voando até o destino (o "ir até" do jogo não funciona com dragões).</summary>
        public static void Voar(Actor d, WorldTile destino, bool paraToca = false)
        {
            if (d == null || destino == null) return;
            long id = d.getID();
            Soltar(d);
            _ator[id] = d;
            _voo[id] = destino;
            if (paraToca) _vooParaToca.Add(id); else _vooParaToca.Remove(id);
        }

        public static void Parar(Actor d)
        {
            if (d == null) return;
            _voo.Remove(d.getID());
            _vooParaToca.Remove(d.getID());
        }

        /// <summary>Guarda o dragão no fosso: fica parado no lugar dele (e some do mapa só se ESCONDER).</summary>
        public static void Guardar(Actor d, WorldTile toca)
        {
            long id = d.getID();
            Parar(d);
            _ator[id] = d;
            _guardado[id] = toca;
            _vaga.Remove(id); // o fosso pode ter mudado: escolhe o lugar de novo
            _guardadoEm[id] = Tempo.Agora;
            Interno.Teleportar(d, Vaga(id, toca));
            try { d.cancelAllBeh(); } catch { }
            Visivel(id, !ESCONDER);
        }

        /// <summary>Tira o dragão do fosso (ele aparece no portão).</summary>
        public static void Soltar(Actor d)
        {
            long id = Interno.Id(d); // -1 se o boneco já foi destruído
            if (id < 0) return;
            _vaga.Remove(id);
            if (!_guardado.Remove(id)) return;
            Visivel(id, true);
        }

        static void Visivel(long id, bool sim)
        {
            if (_componente.TryGetValue(id, out Dragon dg)) Visivel(dg, sim);
        }

        static void Visivel(Dragon dg, bool sim)
        {
            try
            {
                if (dg == null) return;
                SpriteAnimation anim = Interno.Animacao(dg);
                SpriteRenderer r = anim != null ? anim.GetComponent<SpriteRenderer>() : null;
                if (r != null && r.enabled != sim) r.enabled = sim;
            }
            catch { }
        }

        /// <summary>O patch do desenho avisa qual componente visual é de qual dragão.
        /// Também conserta o dragão invisível: o jogo reaproveita o componente de um dragão que morreu
        /// guardado (com o desenho desligado) para outro dragão, que nascia invisível.</summary>
        public static void RegistrarComponente(Actor a, Dragon dg)
        {
            if (a == null || dg == null) return;
            long id = a.getID();
            bool esconder = ESCONDER && _guardado.ContainsKey(id);
            Visivel(dg, !esconder); // liga (ou desliga) o desenho sempre, mesmo que o componente seja o mesmo
            if (_componente.TryGetValue(id, out Dragon antigo) && antigo == dg) return;
            _componente[id] = dg;
        }

        public static int Guardados => _guardado.Count;

        /// <summary>Todo quadro (depois do jogo mover os bonecos): voa os dragões e prende os guardados.</summary>
        public static void Quadro(float dt)
        {
            if (_voo.Count > 0)
            {
                var chegaram = new List<long>();
                foreach (var v in _voo)
                {
                    if (!_ator.TryGetValue(v.Key, out Actor d) || d == null || !d.isAlive() || v.Value == null) { chegaram.Add(v.Key); continue; }
                    Vector2 alvo = new Vector2(v.Value.posV3.x, v.Value.posV3.y);
                    Vector2 novo = Vector2.MoveTowards(d.current_position, alvo, VELOCIDADE * dt);
                    Interno.MoverPara(d, novo);
                    if ((novo - alvo).sqrMagnitude < 0.25f) chegaram.Add(v.Key);
                }
                foreach (long id in chegaram)
                {
                    bool toca = _vooParaToca.Contains(id);
                    WorldTile destino = _voo.TryGetValue(id, out WorldTile t) ? t : null;
                    _voo.Remove(id);
                    _vooParaToca.Remove(id);
                    if (toca && destino != null && _ator.TryGetValue(id, out Actor d) && d != null && d.isAlive())
                        Guardar(d, destino);
                }
            }
            if (_guardado.Count > 0)
            {
                var mortos = new List<long>();
                foreach (var g in _guardado)
                {
                    if (!_ator.TryGetValue(g.Key, out Actor d) || d == null || !d.isAlive()) { mortos.Add(g.Key); continue; }
                    WorldTile lugar = Vaga(g.Key, g.Value);
                    if (d.current_tile != lugar) Interno.Teleportar(d, lugar);
                    else { Interno.Controlar(d); Interno.PararJogo(d); d.current_position = new Vector2(lugar.posV3.x, lugar.posV3.y); } // parado no lugar, sem o jogo puxar
                    // a cada ~1 s segura o comportamento do jogo (senão ele fica decolando/pousando e trocando a animação)
                    if (Time.frameCount % 60 == (int)(g.Key % 60)) try { d.cancelAllBeh(); } catch { }
                }
                // dragão que morreu guardado: religa o desenho antes de esquecer (o jogo reaproveita o componente)
                foreach (long id in mortos) { Visivel(id, true); _guardado.Remove(id); _vaga.Remove(id); _ator.Remove(id); _componente.Remove(id); }
                if (Time.frameCount % 30 == 0) Vigia(); // ~2 vezes por segundo: ninguém fica preso lá dentro
            }
        }

        // ---------------- vigia: dragão NUNCA fica preso no fosso ----------------
        static readonly Dictionary<long, float> _guardadoEm = new Dictionary<long, float>();
        static readonly Dictionary<long, float> _defendendoAte = new Dictionary<long, float>(); // dragão -> até quando fica fora defendendo
        public static float RAIO_DEFESA = 12f;

        /// <summary>
        /// Solta o dragão guardado sempre que ele não deveria estar lá:
        /// - o reino dele não é mais uma casa Targaryen (perdeu o trono, acabou, o dragão mudou de reino, dragão selvagem);
        /// - o fosso dele sumiu ou foi para outro lugar (capital perdida, fosso em ruínas);
        /// - inimigos atacando perto do fosso: dragões jovens e adultos SAEM para defender (antes assistiam escondidos).
        /// </summary>
        static void Vigia()
        {
            var soltar = new List<KeyValuePair<long, string>>();
            foreach (var g in _guardado)
            {
                if (!_ator.TryGetValue(g.Key, out Actor d) || d == null || !d.isAlive()) continue;
                Kingdom k = d.kingdom;
                string motivo = null;
                if (k == null || !k.isAlive() || !Danca.EhCasaTargaryen(k)) motivo = "a casa dele caiu";
                else
                {
                    WorldTile toca = Local(k);
                    if (toca == null) motivo = "o fosso não existe mais";
                    else if (toca != g.Value) motivo = null; // fosso mudou de lugar: o Recolher leva para o novo
                    else if (ModClass.EstagioDe(d) >= Estagio.Jovem && EmGuerra(k))
                    {
                        Estrategia.InimigosPerto(k, toca, (int)RAIO_DEFESA, out int guerreiros, out int dragoes);
                        if (guerreiros >= 3 || dragoes > 0) motivo = "defender o fosso";
                    }
                }
                if (motivo != null) soltar.Add(new KeyValuePair<long, string>(g.Key, motivo));
            }
            foreach (var par in soltar)
            {
                if (!_ator.TryGetValue(par.Key, out Actor d) || d == null) continue;
                Soltar(d);
                if (par.Value == "defender o fosso")
                {
                    _defendendoAte[par.Key] = Tempo.Agora + 40f; // o Recolher não guarda de novo por um tempo
                    try { d.cancelAllBeh(); d.setTask("dragon_fly", true, false, false); } catch { } // o dragão do jogo ataca os inimigos por perto
                    ModClass.Info(d.getName() + " sai do Fosso para defendê-lo!");
                }
                else ModClass.Info(d.getName() + " saiu do Fosso: " + par.Value + ".");
            }
        }

        static bool EmGuerra(Kingdom k)
        {
            try { return k.getWars(false).Any(); } catch { return false; }
        }

        static bool Defendendo(long id) => _defendendoAte.TryGetValue(id, out float ate) && Tempo.Agora < ate;

        /// <summary>Todo dragão do reino sem cavaleiro montado volta voando para o fosso e entra.</summary>
        public static void Recolher(Kingdom k, Dictionary<long, Actor> donoDoDragao, List<Actor> dragoes)
        {
            WorldTile toca = Local(k);
            if (toca == null) return;
            foreach (Actor d in dragoes)
            {
                if (d == null || !d.isAlive() || d.current_tile == null) continue;
                long id = d.getID();
                if (donoDoDragao.TryGetValue(id, out Actor dono) && dono != null && dono.isAlive()
                    && (Cavalgada.EstaMontado(dono) || Cavalgada.FoiChamado(dono) || Socorro.EmSocorro(dono))) continue;
                if (_guardado.TryGetValue(id, out WorldTile onde))
                {
                    if (onde != toca) Guardar(d, toca); // o fosso mudou de lugar
                    continue;
                }
                if (_voo.ContainsKey(id) && _vooParaToca.Contains(id)) continue;
                if (Defendendo(id)) continue; // saiu para defender o fosso: volta depois
                int dx = d.current_tile.x - toca.x, dy = d.current_tile.y - toca.y;
                if (dx * dx + dy * dy <= RAIO * RAIO) Guardar(d, toca);
                else Voar(d, toca, true);
            }
        }

        /// <summary>Troca de mundo: esquece fossos, voos e dragões guardados, e apaga os desenhos dos fossos.</summary>
        public static void Zerar()
        {
            foreach (GameObject go in _visual.Values) if (go != null) UnityEngine.Object.Destroy(go);
            _visual.Clear(); _local.Clear(); _capitalUsada.Clear();
            _vida.Clear(); _destruidoEm.Clear(); _ultimoAlerta.Clear();
            foreach (long id in _guardado.Keys) Visivel(id, true); // ninguém continua invisível depois da troca de mundo
            _ator.Clear(); _voo.Clear(); _vooParaToca.Clear(); _guardado.Clear(); _vaga.Clear(); _componente.Clear();
            _guardadoEm.Clear(); _defendendoAte.Clear();
        }

        /// <summary>Esquece um dragão que morreu ou saiu da casa.</summary>
        public static void Esquecer(long id)
        {
            if (_ator.TryGetValue(id, out Actor d)) Soltar(d);
            _guardado.Remove(id); _vaga.Remove(id); _voo.Remove(id); _vooParaToca.Remove(id); _ator.Remove(id); _componente.Remove(id);
            _guardadoEm.Remove(id); _defendendoAte.Remove(id);
        }

        // ---------------- o fosso pode ser destruído ----------------
        public static float VIDA_MAX = 300f;
        public static float RECONSTRUIR_SEGUNDOS = 180f;
        static readonly Dictionary<long, float> _vida = new Dictionary<long, float>();
        static readonly Dictionary<long, float> _destruidoEm = new Dictionary<long, float>();
        static readonly Dictionary<long, float> _ultimoAlerta = new Dictionary<long, float>();

        public static bool EstaDestruido(Kingdom k) => k != null && _destruidoEm.ContainsKey(k.getID());

        /// <summary>A cada 2 s: guerreiros inimigos, dragões inimigos e fogo perto do fosso tiram vida dele.
        /// Em paz ele se conserta; em ruínas, é reconstruído depois de um tempo sem guerra.</summary>
        public static void Dano(Kingdom k, bool emGuerra)
        {
            long id = k.getID();
            if (_destruidoEm.TryGetValue(id, out float quando))
            {
                if (!emGuerra && Tempo.Agora - quando > RECONSTRUIR_SEGUNDOS)
                {
                    _destruidoEm.Remove(id);
                    _local.Remove(id); // procura o lugar de novo perto da capital atual
                    if (Local(k) != null) ModClass.Aviso("O Fosso dos Dragões de " + k.name + " foi reconstruído!");
                }
                return;
            }
            if (!_local.TryGetValue(id, out WorldTile toca) || toca == null) return;
            if (!_vida.ContainsKey(id)) _vida[id] = VIDA_MAX;

            float dano = 0f;
            int guerreiros = 0, dragoes = 0, fogos = 0; // guardados para dizer a causa no aviso
            if (emGuerra)
            {
                Estrategia.InimigosPerto(k, toca, 8, out guerreiros, out dragoes);
                dano += guerreiros * 3f + dragoes * 15f;
            }
            for (int dx = -3; dx <= 3; dx += 3)
                for (int dy = -3; dy <= 3; dy += 3)
                {
                    WorldTile t = World.world.GetTile(toca.x + dx, toca.y + dy);
                    try { if (t != null && t.isOnFire()) { dano += 4f; fogos++; } } catch { }
                }

            if (dano <= 0f)
            {
                _vida[id] = Mathf.Min(VIDA_MAX, _vida[id] + (emGuerra ? 0f : 3f));
                return;
            }
            _vida[id] -= dano;
            int pct = Mathf.Max(0, Mathf.RoundToInt(_vida[id] * 100f / VIDA_MAX));
            // só avisa quando é sério (abaixo de 85%, ou dragão inimigo chegando), no máximo a cada 30 s.
            // Antes avisava até com 99% por um foguinho, sem dizer o motivo.
            bool serio = pct < 85 || dragoes > 0;
            if (serio && (!_ultimoAlerta.TryGetValue(id, out float ult) || Time.time - ult > 30f))
            {
                _ultimoAlerta[id] = Time.time;
                var causas = new List<string>();
                if (dragoes > 0) causas.Add(dragoes + " dragão(ões) inimigo(s)");
                if (guerreiros > 0) causas.Add(guerreiros + " guerreiro(s) inimigo(s)");
                if (fogos > 0) causas.Add("fogo em volta");
                ModClass.Aviso("O Fosso dos Dragões de " + k.name + " está sob ataque! (" + pct + "%)" +
                               (causas.Count > 0 ? " - " + string.Join(", ", causas) : ""));
            }
            if (_vida[id] <= 0f) Destruir(k, toca);
        }

        static void Destruir(Kingdom k, WorldTile toca)
        {
            long id = k.getID();
            _destruidoEm[id] = Tempo.Agora; // tempo do mundo
            Desenhar(id, toca, true);
            int filhotes = 0, soltos = 0;
            foreach (var g in _guardado.Where(x => x.Value == toca).ToList())
            {
                if (!_ator.TryGetValue(g.Key, out Actor d) || d == null || !d.isAlive()) continue;
                Soltar(d);
                if (ModClass.EstagioDe(d) == Estagio.Filhote)
                {
                    try { d.dieAndDestroy(AttackType.Other); filhotes++; } catch { }
                }
                else soltos++;
            }
            ModClass.Aviso("O Fosso dos Dragões de " + k.name + " foi DESTRUÍDO!" +
                (filhotes > 0 ? " " + filhotes + " filhote(s) morreram nos escombros." : "") +
                (soltos > 0 ? " " + soltos + " dragão(ões) escaparam." : ""));
        }

        /// <summary>Remove tocas de reinos que acabaram.</summary>
        public static void Limpar(HashSet<long> reinosVivos)
        {
            var remover = new List<long>();
            foreach (long id in _local.Keys) if (!reinosVivos.Contains(id)) remover.Add(id);
            foreach (long id in remover)
            {
                _local.Remove(id);
                _capitalUsada.Remove(id);
                _vida.Remove(id);
                _destruidoEm.Remove(id);
                if (_visual.TryGetValue(id, out GameObject go) && go != null) UnityEngine.Object.Destroy(go);
                _visual.Remove(id);
            }
        }

        // ---------------- visual: cúpula de pedra com portão em arco ----------------
        static void Desenhar(long id, WorldTile t, bool ruina = false)
        {
            if (!_visual.TryGetValue(id, out GameObject go) || go == null)
            {
                go = new GameObject("FossoDosDragoes_" + id);
                var r = go.AddComponent<SpriteRenderer>();
                r.sprite = SpriteFosso();
                r.sortingLayerID = PatchDragao.CamadaTopo();
                r.sortingOrder = 100; // acima das árvores, abaixo dos dragões (30000)
                _visual[id] = go;
            }
            go.transform.position = new Vector3(t.posV3.x, t.posV3.y, 0f);
            var sr = go.GetComponent<SpriteRenderer>();
            if (sr != null)
            {
                Sprite s = ruina ? SpriteRuina() : SpriteFosso();
                sr.sprite = s;
                sr.color = (ruina && s == SpriteFosso()) ? new Color(.35f, .3f, .3f) : Color.white; // sem arquivo: fosso escurecido
            }
        }

        static Sprite _spriteRuina;
        static Sprite SpriteRuina()
        {
            if (_spriteRuina == null) _spriteRuina = CarregarDoArquivo("fosso_ruina.txt");
            return _spriteRuina ?? SpriteFosso();
        }

        static Sprite SpriteFosso()
        {
            if (_sprite != null) return _sprite;
            _sprite = CarregarDoArquivo("fosso.txt");
            if (_sprite != null) return _sprite;
            return SpriteSimples();
        }

        /// <summary>Lê o desenho detalhado de fosso.txt (largura altura, depois RRGGBBAA por pixel, de cima para baixo).</summary>
        static Sprite CarregarDoArquivo(string nome)
        {
            try
            {
                string arq = System.IO.Path.Combine(ModClass._pastaMod ?? "", nome);
                if (!System.IO.File.Exists(arq)) return null;
                string[] linhas = System.IO.File.ReadAllLines(arq);
                string[] tam = linhas[0].Split(' ');
                int w = int.Parse(tam[0]), h = int.Parse(tam[1]);
                var cores = new Color32[w * h];
                for (int y = 0; y < h; y++)
                {
                    string[] px = linhas[1 + y].Split(' ');
                    for (int x = 0; x < w; x++)
                    {
                        uint v = Convert.ToUInt32(px[x], 16);
                        cores[(h - 1 - y) * w + x] = new Color32((byte)(v >> 24), (byte)(v >> 16), (byte)(v >> 8), (byte)v);
                    }
                }
                var tex = new Texture2D(w, h, TextureFormat.RGBA32, false) { filterMode = FilterMode.Point, wrapMode = TextureWrapMode.Clamp };
                tex.SetPixels32(cores);
                tex.Apply();
                // 12 pixels por casa: o fosso ocupa umas 9 x 9 casas; o ponto de apoio fica na base da escadaria
                return Sprite.Create(tex, new Rect(0, 0, w, h), new Vector2(.5f, 7f / h), 12f);
            }
            catch (Exception e)
            {
                ModClass.Erro("Não consegui ler " + nome + ": " + e.Message);
                return null;
            }
        }

        static Sprite SpriteSimples()
        {
            const int W = 64, H = 48;
            var c = new Color32[W * H];
            Color32 vazio = new Color32(0, 0, 0, 0);
            for (int i = 0; i < c.Length; i++) c[i] = vazio;

            Color32 contorno = new Color32(30, 24, 22, 255);
            Color32 pedraEsc = new Color32(92, 84, 76, 255);
            Color32 pedra = new Color32(132, 122, 110, 255);
            Color32 pedraClara = new Color32(170, 160, 146, 255);
            Color32 portao = new Color32(18, 12, 12, 255);
            Color32 vermelho = new Color32(150, 20, 24, 255);
            Color32 brasa = new Color32(230, 110, 30, 255);

            float cx = W / 2f;
            // base (muralha circular vista de lado): y de 4 a 18
            for (int y = 0; y < H; y++)
                for (int x = 0; x < W; x++)
                {
                    float dx = (x + .5f - cx) / 30f;
                    // muralha
                    if (y >= 4 && y <= 18 && Mathf.Abs(dx) <= 1f)
                    {
                        bool junta = (y % 5 == 0) || ((x + (y / 5) * 3) % 8 == 0);
                        c[y * W + x] = junta ? pedraEsc : (dx < -.5f ? pedraEsc : pedra);
                    }
                    // cúpula: meia elipse sobre a muralha
                    float dy = (y - 18f) / 26f;
                    if (y > 18 && dx * dx + dy * dy <= 1f)
                    {
                        bool faixa = (y - 18) % 6 == 0 || Mathf.Abs(Mathf.Repeat((x - cx) / Mathf.Max(.3f, Mathf.Sqrt(1 - dy * dy)), 9f)) < 1f;
                        Color32 cor = dx < -.35f ? pedraEsc : (dx > .35f ? pedra : pedraClara);
                        c[y * W + x] = faixa ? pedraEsc : cor;
                    }
                }
            // portão em arco no centro, com brilho de fogo lá dentro
            for (int y = 4; y <= 22; y++)
                for (int x = 0; x < W; x++)
                {
                    float dx = (x + .5f - cx) / 7f;
                    float topo = 15f + 7f * Mathf.Sqrt(Mathf.Max(0f, 1f - dx * dx));
                    if (Mathf.Abs(dx) <= 1f && y <= topo)
                        c[y * W + x] = (y <= 6 && Mathf.Abs(dx) < .6f) ? brasa : portao;
                }
            // estandarte vermelho no topo
            for (int y = 42; y < 48; y++) c[y * W + (int)cx] = contorno;
            for (int y = 44; y < 48; y++) for (int x = (int)cx + 1; x < (int)cx + 6; x++) c[y * W + x] = vermelho;
            // contorno
            var saida = (Color32[])c.Clone();
            for (int y = 0; y < H; y++)
                for (int x = 0; x < W; x++)
                {
                    if (c[y * W + x].a != 0) continue;
                    bool vizinho = (x > 0 && c[y * W + x - 1].a != 0) || (x < W - 1 && c[y * W + x + 1].a != 0)
                                || (y > 0 && c[(y - 1) * W + x].a != 0) || (y < H - 1 && c[(y + 1) * W + x].a != 0);
                    if (vizinho) saida[y * W + x] = contorno;
                }
            var tex = new Texture2D(W, H, TextureFormat.RGBA32, false) { filterMode = FilterMode.Point, wrapMode = TextureWrapMode.Clamp };
            tex.SetPixels32(saida);
            tex.Apply();
            // 8 pixels por casa: o fosso ocupa umas 8 x 6 casas
            _sprite = Sprite.Create(tex, new Rect(0, 0, W, H), new Vector2(.5f, .1f), 8f);
            return _sprite;
        }
    }
}
