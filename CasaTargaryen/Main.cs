using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using HarmonyLib;
using NeoModLoader.api;
using UnityEngine;

namespace CasaTargaryen
{
    /// <summary>
    /// Casa Targaryen - v0.2 (teste)
    /// - Traço "Sangue do Dragão": passa de pais para filhos; imunidade a fogo e mais força.
    /// - Reino cujo rei tem o traço vira "Casa Targaryen".
    /// - Rei, príncipes e princesas recebem nome valiriano e um dragão próprio, que é do reino.
    /// - Todo dragão tem genes: formato e cores únicos. Filhotes misturam os pais com mutações.
    /// - Dragões crescem (filhote, jovem, adulto, ancião) e dragões adultos do reino procriam.
    /// - Dragões com dono aparecem com o montador ou a montadora em cima.
    /// </summary>
    public class ModClass : BasicMod<ModClass>
    {
        public const string TRAIT_ID = "sangue_do_dragao";
        const string NOME_CASA = "Casa Targaryen";

        // ---- configuração (pode mudar no arquivo config.txt da pasta do mod) ----
        public static bool VisualAtivo = true;
        public static bool VIRAR = true;       // espelha o desenho: nosso dragão é pintado olhando para a DIREITA, o do jogo olha para a esquerda (sem isso voa de costas)
        public static float ESCALA = 1.0f;     // tamanho do desenho em relação ao dragão original
        static int MAX_DRAGOES_POR_REINO = 5;
        static float INTERVALO_CRIA = 25f;     // segundos entre tentativas de procriar
        static float CHANCE_CRIA = 0.3f;
        static float ESPERA_CRIA = 180f;       // segundos que um dragão espera para procriar de novo
        static int IDADE_JOVEM = 3, IDADE_ADULTO = 10, IDADE_ANCIAO = 60;

        static readonly string[] NOMES_HOMENS =
        {
            "Aegon", "Aemon", "Aenys", "Aerion", "Aemond", "Baelon", "Daemon", "Daeron",
            "Jaehaerys", "Maekar", "Maegor", "Viserys", "Valarr", "Aerys", "Rhaegar", "Lucerys"
        };
        static readonly string[] NOMES_MULHERES =
        {
            "Rhaenys", "Visenya", "Rhaenyra", "Alysanne", "Helaena", "Daenerys", "Rhaena",
            "Baela", "Daena", "Elaena", "Saera", "Shaera", "Vaella", "Aerea", "Gael", "Naerys"
        };
        static readonly string[] NOMES_DRAGOES =
        {
            "Balerion", "Vhagar", "Meraxes", "Caraxes", "Syrax", "Vermithor", "Meleys",
            "Sunfyre", "Dreamfyre", "Seasmoke", "Tessarion", "Moondancer", "Arrax",
            "Tyraxes", "Vermax", "Morghul", "Shrykos", "Silverwing", "Quicksilver", "Grey Ghost"
        };

        // dono (id) -> dragão  e  dragão (id) -> dono
        static readonly Dictionary<long, Actor> _dragoes = new Dictionary<long, Actor>();
        static readonly Dictionary<long, Actor> _donoDoDragao = new Dictionary<long, Actor>();
        static readonly Dictionary<long, float> _proximaCria = new Dictionary<long, float>();
        static readonly Dictionary<long, Estagio> _estagioVisto = new Dictionary<long, Estagio>();
        static readonly HashSet<long> _renomeados = new HashSet<long>();
        static readonly HashSet<long> _semImunidade = new HashSet<long>();
        float _timer, _timerCria, _timerSalvar, _timerLegit;

        protected override void OnModLoad()
        {
            try
            {
                string pasta = GetDeclaration().FolderPath;
                _pastaMod = pasta;
                LerConfig(pasta);
                // linhagem e genes agora são lidos por mundo, quando o mundo termina de carregar (Mundo.cs)
                Mundo.Iniciar(pasta);
                CriarTraco();
                Linhagem.CriarTracoSemente();
                Textos();
                new Harmony("alandre.casatargaryen").PatchAll(typeof(ModClass).Assembly);
                LogInfo("Casa Targaryen v1.29 carregada! Clique num rei e aperte T para fundar a casa.");
            }
            catch (Exception e)
            {
                LogError("Erro ao carregar Casa Targaryen: " + e);
            }
        }

        // ---------------- configuração ----------------
        static void LerConfig(string pasta)
        {
            string arq = Path.Combine(pasta, "config.txt");
            if (!File.Exists(arq)) return;
            foreach (string l in File.ReadAllLines(arq))
            {
                int eq = l.IndexOf('=');
                if (eq <= 0 || l.TrimStart().StartsWith("#")) continue;
                string k = l.Substring(0, eq).Trim().ToLowerInvariant(), v = l.Substring(eq + 1).Trim();
                try
                {
                    switch (k)
                    {
                        case "visual_dragoes": VisualAtivo = v.ToLowerInvariant() == "sim"; break;
                        case "virar_desenho": VIRAR = v.ToLowerInvariant() == "sim"; break;
                        // sim: dragão guardado some do mapa (como antes). nao: fica visível pousado em volta do fosso
                        case "avisos_mortes": PatchObituario.AVISAR = v.ToLowerInvariant() != "nao" && v.ToLowerInvariant() != "não"; break;
                        case "esconder_no_fosso": Toca.ESCONDER = v.ToLowerInvariant() == "sim"; break;
                        case "inteligencia": { string x = v.Trim().ToLowerInvariant(); Estrategia.ATIVA = !(x == "nao" || x == "não" || x == "false"); } break;
                        case "avisos_estrategia": Estrategia.AVISOS = v.Trim().ToLower(); break;
                        case "casamentos": { string x = v.Trim().ToLowerInvariant(); Casamento.ATIVO = !(x == "nao" || x == "não" || x == "false"); } break;
                        case "chance_sangue_misto": Casamento.CHANCE_SANGUE_MISTO = float.Parse(v, CultureInfo.InvariantCulture); break;
                        case "escala": ESCALA = float.Parse(v, CultureInfo.InvariantCulture); break;
                        case "max_dragoes_por_reino": MAX_DRAGOES_POR_REINO = int.Parse(v); break;
                        case "chance_cria": CHANCE_CRIA = float.Parse(v, CultureInfo.InvariantCulture); break;
                        case "espera_cria_segundos": ESPERA_CRIA = float.Parse(v, CultureInfo.InvariantCulture); break;
                        case "idade_jovem": IDADE_JOVEM = int.Parse(v); break;
                        case "idade_adulto": IDADE_ADULTO = int.Parse(v); break;
                        case "idade_anciao": IDADE_ANCIAO = int.Parse(v); break;
                        // controle de filhos da família (Familia.cs)
                        case "filhos_max": Familia.FILHOS_MAX = int.Parse(v); Familia.ATIVO = Familia.FILHOS_MAX > 0; break;
                        case "intervalo_filhos_anos": Familia.INTERVALO_ANOS = int.Parse(v); break;
                        case "chance_bastardo": Casos.CHANCE = float.Parse(v, CultureInfo.InvariantCulture); break;
                        // visual dos dragões: pixel (estilo WorldBox) ou detalhado (antigo)
                        case "estilo_desenho": PintorDragao.PIXEL = v.Trim().ToLowerInvariant() == "detalhado" ? 1 : Math.Max(2, PintorDragao.PIXEL); break;
                        case "tamanho_pixel": if (PintorDragao.PIXEL > 1) PintorDragao.PIXEL = Mathf.Clamp(int.Parse(v), 2, 6); break; // só vale no estilo pixel
                        case "chance_domar": CHANCE_DOMAR = float.Parse(v, CultureInfo.InvariantCulture); break;
                    }
                }
                catch { LogWarning("config.txt: valor inválido em '" + l + "'"); }
            }
        }

        // ---------------- traço e textos ----------------
        static ActorTrait _traco;

        static void CriarTraco()
        {
            var t = new ActorTrait();
            _traco = t;
            t.id = TRAIT_ID;
            t.group_id = "special";
            t.path_icon = "ui/Icons/actor_traits/iconDragonslayer";
            t.rarity = Rarity.R3_Legendary;
            t.rate_inherit = 100;
            t.rate_birth = 0;
            t.can_be_given = true;
            t.can_be_removed = true;
            t.base_stats = new BaseStats();
            try
            {
                t.base_stats["health"] = 60f;
                t.base_stats["damage"] = 12f;
                t.base_stats["armor"] = 5f;
            }
            catch (Exception e) { LogWarning("Status do traço não aplicados: " + e.Message); }
            AssetManager.traits.add(t);
            t.unlock(true);
        }

        static void Textos()
        {
            void add(string k, string v) => LocalizedTextManager.add(k, v, true, null, false);
            string desc = "Cabelo branco da linhagem valiriana. Digno de montar um dragão.";
            add("trait_" + TRAIT_ID, "Sangue do Dragão");
            add("trait_" + TRAIT_ID + "_info", desc);
            add("trait_" + TRAIT_ID + "_info_2", "Passa para todos os filhos.");
            add(TRAIT_ID, "Sangue do Dragão");
            add(TRAIT_ID + "_info", desc);
        }

        public static void Erro(string msg) => LogError(msg);
        public static void Info(string msg) => LogInfo(msg);

        // ---------------- usado pelo desenho ----------------
        public static Estagio EstagioDe(Actor dragao)
        {
            int idade = 0;
            try { idade = dragao.getAge(); } catch { }
            if (idade < IDADE_JOVEM) return Estagio.Filhote;
            if (idade < IDADE_ADULTO) return Estagio.Jovem;
            if (idade < IDADE_ANCIAO) return Estagio.Adulto;
            return Estagio.Anciao;
        }

        /// <summary>Como o dragão fica com o dono montado (Nenhuma se não tem dono).</summary>
        public static Montaria MontariaPossivel(Actor dragao)
        {
            Actor dono = DonoDe(dragao);
            if (dono == null) return Montaria.Nenhuma;
            return Interno.EhMulher(dono) ? Montaria.Montadora : Montaria.Montador;
        }

        public static Montaria MontariaDe(Actor dragao)
        {
            Actor dono = DonoDe(dragao);
            if (dono == null) return Montaria.Nenhuma;
            if (!Cavalgada.EstaMontado(dono)) return Montaria.Nenhuma; // a pé: dragão sem cavaleiro
            return Interno.EhMulher(dono) ? Montaria.Montadora : Montaria.Montador;
        }

        // ---------------- ciclo principal ----------------
        // depois do jogo mover os bonecos: o mod voa os dragões, prende os guardados e leva os cavaleiros
        void LateUpdate()
        {
            try
            {
                if (!Mundo.Pronto()) return; // sem mundo, ou trocando de mundo: espera
                _relogio.Restart();
                Tempo.Atualizar(); // relógio do mundo: acelera com o jogo e para quando pausado
                Toca.Quadro(Tempo.Delta);
                GuerraDragao.Quadro(Tempo.Delta); // rasantes dos dragões em missão de guerra
                Cavalgada.Carregar(_dragoes);
                Marcador.Quadro(); // seta vermelha acompanha o montador
                Interno.ManterLado(); // o jogo não vira o dragão contra o lado do voo do mod (pisca-pisca)
                Interno.AtualizarControle(); // quem o mod está movendo: o jogo não anda com eles (vai e volta)
                _relogio.Stop();
                Medir("voo e montaria (todo quadro)", _relogio.Elapsed.TotalMilliseconds);
                if (VisualAtivo)
                {
                    _relogio.Restart();
                    PatchDragao.Renovar(); // desenhos apagados (cresceu / -/+): redesenha antes de aparecer na tela
                    PintorDragao.ProcessarFila(PatchDragao.Referencia, VIRAR, ESCALA);
                    _relogio.Stop();
                    Medir("pintar dragoes", _relogio.Elapsed.TotalMilliseconds);
                }
            }
            catch (Exception e)
            {
                if (_avisouQuadro) return;
                _avisouQuadro = true;
                LogError("Erro ao mover dragões: " + e);
            }
        }
        bool _avisouQuadro;

        // ---------------- ciclo principal, dividido em 4 fases (uma a cada 0,5 s) ----------------
        // Assim o trabalho não cai todo no mesmo quadro (evita "solavancos" a cada 2 s).
        int _fase;
        bool _vezDeCriar, _vezDeLegitimar;
        readonly List<Kingdom> _casas = new List<Kingdom>();

        // medidor de desempenho: tempo gasto pelo mod (F8 mostra na tela; a cada 60 s vai para o log)
        static readonly Dictionary<string, double> _ms = new Dictionary<string, double>();
        static readonly System.Diagnostics.Stopwatch _relogio = new System.Diagnostics.Stopwatch();
        static float _timerMedidor;
        public static void Medir(string parte, double ms)
        {
            _ms.TryGetValue(parte, out double t);
            _ms[parte] = t + ms;
        }
        static string Relatorio(float segundos)
        {
            Medidor.Descarregar(); // inclui o tempo dos ganchos dentro do jogo (dano, morte, desenho...)
            double total = 0;
            var sb = new System.Text.StringBuilder("Casa Targaryen - desempenho (ms por segundo):");
            foreach (var p in _ms.OrderByDescending(x => x.Value))
            {
                total += p.Value;
                sb.Append("\n  ").Append(p.Key).Append(": ").Append((p.Value / segundos).ToString("0.00"));
            }
            sb.Append("\n  TOTAL: ").Append((total / segundos).ToString("0.00")).Append(" ms/s")
              .Append("  | viradas do jogo desfeitas: ").Append(Interno.Desvirados)
              .Append("  | desenhos prontos: ").Append(PintorDragao.Guardados)
              .Append(", na fila: ").Append(PintorDragao.NaFila);
            return sb.ToString();
        }

        void Update()
        {
            float dt = Time.deltaTime;
            try { if (!Mundo.Pronto()) return; } // sem mundo, ou trocando de mundo: nada a fazer
            catch (Exception e) { LogError("Erro ao abrir os dados do mundo: " + e); return; }
            Atalhos();
            _timerMedidor += dt;
            try
            {
                if (Input.GetKeyDown(KeyCode.F8))
                {
                    string r = Relatorio(Mathf.Max(1f, _timerMedidor));
                    LogInfo(r);
                    try { WorldTip.showNow(r, false, "top", 8f, null); } catch { WorldTip.showNowTop(r, false); }
                }
            }
            catch { }
            if (_timerMedidor >= 60f)
            {
                LogInfo(Relatorio(_timerMedidor));
                _ms.Clear();
                _timerMedidor = 0f;
            }

            // jogo pausado: a família, os dragões e a guerra também param (antes continuavam com o jogo parado)
            if (Tempo.Pausado) return;
            // nascimentos e legitimações contam no tempo do MUNDO (acompanham a velocidade x5, x40...)
            _timer += dt; _timerSalvar += dt; _timerCria += Tempo.Delta; _timerLegit += Tempo.Delta;
            try { if (World.world?.units != null && !Config.worldLoading) Familia.Atualizar(dt); } catch { } // filhos vivos de cada Targaryen
            _timerSocorro += dt;
            if (_timerSocorro >= 0.5f) { _timerSocorro = 0f; try { if (World.world?.units != null && !Config.worldLoading) Socorro.Atualizar(); } catch { } }
            if (_timer < 0.5f) return;
            _timer = 0f;
            try
            {
                if (World.world == null || Config.worldLoading || World.world.kingdoms == null) return;
                _relogio.Restart();
                string nome = "?";
                switch (_fase)
                {
                    case 0:
                        nome = "linhagem";
                        _dragoesPorReino.Clear(); // listas de dragões refeitas neste ciclo
                        _selvagens = null;
                        GarantirDesbloqueio();
                        Linhagem.RestaurarVinculos();
                        Linhagem.Atualizar();
                        _casas.Clear();
                        var semRei = new HashSet<long>();   // casas esperando novo rei: mantêm a cor
                        foreach (Kingdom k in World.world.kingdoms.list)
                        {
                            if (k == null || !k.isAlive() || !k.isCiv()) continue;
                            if (!k.hasKing()) { if (Danca.EhCasaTargaryen(k)) semRei.Add(k.getID()); continue; }
                            Actor rei = k.king;
                            if (rei == null || !rei.isAlive() || !rei.hasTrait(TRAIT_ID)) continue;
                            _casas.Add(k);
                            Sucessao.Anotar(k); // lembra o rei, para os filhos dele herdarem o trono
                        }
                        Danca.AtualizarCasas(_casas, semRei);
                        Danca.Destronadas(); // reino que perdeu o trono deixa de se chamar Targaryen
                        // casas esperando novo rei: guardadas para os dragões delas continuarem na guerra
                        _semRei.Clear();
                        foreach (Kingdom k in World.world.kingdoms.list)
                            if (k != null && k.isAlive() && semRei.Contains(k.getID())) _semRei.Add(k);
                        break;
                    case 1:
                        nome = "casas e dragoes";
                        _vezDeCriar = _timerCria >= INTERVALO_CRIA;
                        if (_vezDeCriar) _timerCria = 0f;
                        _vezDeLegitimar = _timerLegit >= 60f;
                        if (_vezDeLegitimar) _timerLegit = 0f;
                        Casamento.Atualizar();
                        foreach (Kingdom k in _casas)
                        {
                            if (k == null || !k.isAlive() || k.king == null) continue;
                            CuidarDaCasa(k, k.king);
                            Linhagem.CuidarDosBastardos(k, _vezDeLegitimar);
                            NascerParaQuemNuncaTeve(k);
                        }
                        Casos.Verificar(_casas); // de vez em quando um caso fora do casamento: nasce um Snow
                        foreach (Kingdom k in _semRei)
                            if (k != null && k.isAlive()) CuidarDaCasa(k, null); // sem rei: só a família e os dragões
                        break;
                    case 2:
                        nome = "fosso e crescimento";
                        foreach (Kingdom k in _casas)
                        {
                            if (k == null || !k.isAlive()) continue;
                            bool emGuerra = false;
                            try { emGuerra = k.getWars(false).Any(); } catch { }
                            Toca.Dano(k, emGuerra);
                            Toca.Recolher(k, _donoDoDragao, DragoesDoReino(k));
                            CrescerDragoes(k);
                            if (_vezDeCriar) Procriar(k);
                        }
                        var vivos = new HashSet<long>();
                        foreach (Kingdom k in _casas) if (k != null) vivos.Add(k.getID());
                        Toca.Limpar(vivos);
                        break;
                    case 3:
                        nome = "estrategia e duelos";
                        Estrategia.Atualizar(2f);
                        LimparMortos(); // antes dos duelos: tira vínculos de bonecos mortos/reaproveitados
                        Danca.Duelos(_dragoes, _donoDoDragao);
                        if (_timerSalvar > 30f) { _timerSalvar = 0f; BancoGenes.SalvarSeMudou(); Linhagem.Salvar(_dragoes); }
                        break;
                }
                _fase = (_fase + 1) % 4;
                _relogio.Stop();
                Medir(nome, _relogio.Elapsed.TotalMilliseconds);
            }
            catch (Exception e)
            {
                _fase = (_fase + 1) % 4;
                LogError("Erro no ciclo da Casa Targaryen: " + e);
            }
        }

        // o jogo carrega o progresso do jogador depois do mod e "tranca" traços novos de novo
        float _timerDesbloqueio = 99f;
        void GarantirDesbloqueio()
        {
            _timerDesbloqueio += 2f;
            if (_timerDesbloqueio < 10f) return;
            _timerDesbloqueio = 0f;
            try
            {
                if (_traco != null && !_traco.isUnlocked()) _traco.unlock(true);
                if (Linhagem.TracoSemente != null && !Linhagem.TracoSemente.isUnlocked()) Linhagem.TracoSemente.unlock(true);
            }
            catch { }
        }

        // ---------------- avisos na tela ----------------
        public static void Aviso(string msg)
        {
            LogInfo(msg);
            try { WorldTip.showNowTop(msg, false); } catch { }
        }

        // personagem com a janela aberta (lupa) ou selecionado ou seguido pela câmera
        static Actor PersonagemEscolhido()
        {
            Actor a = null;
            try { a = SelectedObjects.getSelectedNanoObject() as Actor; } catch { }
            if (a == null) try { a = SelectedUnit.unit; } catch { }
            if (a == null) try { a = MoveCamera.getFocusUnit(); } catch { }
            return a != null && a.isAlive() ? a : null;
        }

        // ---------------- dono e histórico do dragão aberto com a lupa ----------------
        long _ultimoDragaoMostrado = -1;
        void MostrarDragaoEscolhido()
        {
            try
            {
                if (World.world == null || Config.worldLoading) return;
                bool h = Input.GetKeyDown(KeyCode.H);
                bool j = Input.GetKeyDown(KeyCode.J); // J = câmera vai até o montador (ou até o dragão)
                Actor a = PersonagemEscolhido();
                if (a == null) { _ultimoDragaoMostrado = -1; return; }
                if (a.asset == null || a.asset.id != "dragon")
                {
                    // H com um Targaryen aberto: mostra o dragão dele (útil quando o dragão está guardado no Fosso)
                    if (h && TemDragao(a, out Actor seu))
                    {
                        string t2 = Historico.Texto(seu, a);
                        LogInfo(t2);
                        try { WorldTip.showNow(t2, false, "top", 8f, null); } catch { WorldTip.showNowTop(t2, false); }
                    }
                    // J com um Targaryen aberto: a câmera vai até o dragão dele, com a seta em cima
                    if (j && TemDragao(a, out Actor dragaoDele)) IrAte(dragaoDele, "Indo até " + dragaoDele.getName() + ", o dragão de " + a.getName() + ".");
                    return;
                }
                Actor dono = DonoDe(a);

                // dragão continua aberto: a seta continua em cima do montador
                if (dono != null) Marcador.Manter(dono);
                if (j)
                {
                    if (dono != null) IrAte(dono, "Indo até " + dono.getName() + ", montador(a) de " + a.getName() + ".");
                    else Aviso(a.getName() + " não tem montador.");
                }

                if (!h && a.getID() == _ultimoDragaoMostrado) return;
                _ultimoDragaoMostrado = a.getID();
                string txt = Historico.Texto(a, dono);
                LogInfo(txt);
                try { WorldTip.showNow(txt, false, "top", 8f, null); }
                catch { WorldTip.showNowTop(txt, false); }
                // seta vermelha em cima do montador, para achar ele no mapa
                if (dono != null) Marcador.Mostrar(dono); else Marcador.Esconder();
            }
            catch { }
        }

        /// <summary>Leva a câmera até alguém e fica seguindo, com a seta vermelha em cima.</summary>
        static void IrAte(Actor alvo, string msg)
        {
            if (alvo == null || !alvo.isAlive()) return;
            Marcador.Mostrar(alvo, 10f);
            // setFocusUnit é público no jogo: a câmera vai até a pessoa e fica seguindo
            try { MoveCamera.setFocusUnit(alvo); }
            catch (Exception e) { LogWarning("Não consegui mover a câmera: " + e.Message); }
            Aviso(msg);
        }

        // ---------------- M: chamar o dragão (montar / descer) ----------------
        void MontarNaTecla()
        {
            try
            {
                if (World.world == null || Config.worldLoading || !Input.GetKeyDown(KeyCode.M)) return;
                Actor a = PersonagemEscolhido();
                if (a != null && a.asset != null && a.asset.id == "dragon") a = DonoDe(a); // dragão aberto: vale o dono dele
                if (a == null) { Aviso("Abra um Targaryen (ou o dragão dele) com a lupa e aperte M."); return; }
                if (!TemDragao(a, out Actor d)) { Aviso(a.getName() + " não tem dragão."); return; }
                if (!a.isAdult()) { Aviso(a.getName() + " é pequeno(a) demais para montar."); return; }
                if (EstagioDe(d) < Estagio.Jovem) { Aviso(d.getName() + " ainda é filhote e não aguenta cavaleiro."); return; }
                bool montar = Socorro.AlternarVontade(a);
                Aviso(montar ? a.getName() + " chama " + d.getName() + " e vai montar! (M de novo para descer)"
                             : a.getName() + " vai descer de " + d.getName() + (Cavalgada.EstaMontado(a) ? " (na guerra continua montado)." : "."));
            }
            catch (Exception e) { LogError("Erro na tecla M: " + e.Message); }
        }

        // ---------------- Shift+G: árvore genealógica ----------------
        void ArvoreNaTela()
        {
            try
            {
                // Shift+G (o G sozinho é do Worldfall: possuir uma criatura)
                bool shiftG = Input.GetKeyDown(KeyCode.G) && (Input.GetKey(KeyCode.LeftShift) || Input.GetKey(KeyCode.RightShift));
                if (World.world == null || Config.worldLoading || !shiftG) return;
                Actor a = PersonagemEscolhido();
                string resumo = a != null ? Arvore.Resumo(a) : "Árvore da Casa Targaryen";
                string caminho = Arvore.GerarPagina();
                LogInfo(resumo + "\nÁrvore salva em: " + caminho);
                string msg = resumo + "\n(árvore completa aberta no navegador)";
                try { WorldTip.showNow(msg, false, "top", 8f, null); } catch { WorldTip.showNowTop(msg, false); }
                Application.OpenURL("file:///" + caminho.Replace("\\", "/"));
            }
            catch (Exception e) { LogError("Erro na árvore genealógica: " + e); }
        }

        // ---------------- atalhos de teclado ----------------
        // T  = dá o Sangue do Dragão ao personagem com a janela aberta (se for rei, funda a casa)
        // Shift+T = tira o sangue
        bool _tecladoFalhou, _avisouInicio;
        public static string _pastaMod;

        static void SalvarEscala()
        {
            try
            {
                string arq = Path.Combine(_pastaMod ?? "", "config.txt");
                if (!File.Exists(arq)) return;
                var linhas = new List<string>(File.ReadAllLines(arq));
                string nova = "escala = " + ESCALA.ToString("0.###", CultureInfo.InvariantCulture);
                int idx = linhas.FindIndex(l => l.TrimStart().StartsWith("escala"));
                if (idx >= 0) linhas[idx] = nova; else linhas.Add(nova);
                File.WriteAllLines(arq, linhas);
            }
            catch { }
        }

        void Atalhos()
        {
            try
            {
                bool menor = Input.GetKeyDown(KeyCode.Minus) || Input.GetKeyDown(KeyCode.KeypadMinus);
                bool maior = Input.GetKeyDown(KeyCode.Equals) || Input.GetKeyDown(KeyCode.KeypadPlus);
                if (menor || maior)
                {
                    ESCALA = Mathf.Clamp(menor ? ESCALA * 1.2f : ESCALA / 1.2f, 0.1f, 20f);
                    PintorDragao.LimparTudo();
                    SalvarEscala();
                    Aviso("Tamanho dos dragões: " + Mathf.RoundToInt(100f / ESCALA) + "% (muda na próxima animação)");
                }
            }
            catch { }

            MostrarDragaoEscolhido();
            ArvoreNaTela();
            MontarNaTecla();

            if (!_avisouInicio && World.world != null && !Config.worldLoading && World.world.units != null && World.world.units.Count > 0)
            {
                _avisouInicio = true;
                Aviso("Casa Targaryen ativa! Abra um rei com a lupa e aperte T.");
            }
            if (_tecladoFalhou) return;
            bool apertou;
            try { apertou = Input.GetKeyDown(KeyCode.T); }
            catch (Exception e)
            {
                _tecladoFalhou = true;
                LogError("Teclado indisponível para o atalho T: " + e.Message);
                return;
            }
            if (!apertou || World.world == null) return;
            try
            {
                Actor a = PersonagemEscolhido();
                if (a == null)
                {
                    Aviso("Casa Targaryen: abra um personagem com a lupa e aperte T.");
                    return;
                }
                bool shift = Input.GetKey(KeyCode.LeftShift) || Input.GetKey(KeyCode.RightShift);
                if (shift)
                {
                    a.removeTrait(TRAIT_ID);
                    a.removeTrait(Linhagem.SEMENTE_ID);
                    Aviso(a.getName() + " não tem mais sangue de dragão.");
                    return;
                }
                if (a.hasTrait(TRAIT_ID)) { Aviso(a.getName() + " já tem o Sangue do Dragão."); return; }
                a.addTrait(TRAIT_ID, false);
                Linhagem.TornarLegitimo(a, false);
                Aviso(a.getName() + " recebeu o Sangue do Dragão!" +
                      (a.isKing() ? " Nasce a Casa Targaryen!" : " (Só vira casa se for rei.)"));
            }
            catch (Exception e) { LogError("Erro no atalho T: " + e); Aviso("Casa Targaryen: erro no atalho T (veja o log)."); }
        }

        static readonly List<Kingdom> _semRei = new List<Kingdom>();
        float _timerSocorro;

        void CuidarDaCasa(Kingdom k, Actor rei)
        {

            // clã da família real com o nome da casa
            try
            {
                if (rei != null && rei.clan != null && rei.clan.name != Linhagem.SOBRENOME) rei.clan.setName(Linhagem.SOBRENOME, true);
            }
            catch { }

            // família real: o rei e TODOS os Targaryen legítimos do reino (bastardos ficam de fora).
            // Antes eram só os filhos do rei: irmãos, netos e sobrinhos ganhavam dragão mas nunca montavam nele.
            // rei == null: casa esperando um novo rei. Os dragões dela continuam lutando (antes ficavam parados).
            var realeza = new List<Actor>();
            if (rei != null) realeza.Add(rei);
            foreach (Actor membro in k.getUnits())
            {
                if (membro == null || membro == rei || !membro.isAlive()) continue;
                if (membro.asset != null && membro.asset.id == "dragon") continue;
                if (!membro.hasTrait(TRAIT_ID) || !Linhagem.EhLegitimo(membro)) continue;
                realeza.Add(membro);
            }
            Regencia(k, realeza);

            int noReino = ContarDragoes(k);
            foreach (Actor membro in realeza)
            {
                // ninguém é imune ao fogo de dragão (tira a imunidade que versões antigas davam)
                if (_semImunidade.Add(membro.getID()) && membro.hasTrait("fire_proof")) membro.removeTrait("fire_proof");
                NomeValiriano(membro);

                if (TemDragao(membro, out Actor dragao))
                {
                    Interno.DefinirReino(dragao, k);
                    Cavalgada.Decidir(membro, dragao, k);
                    continue;
                }
                if (!membro.isAdult()) continue;

                // dragão órfão (o cavaleiro morreu) pode ser reivindicado por quem está sem dragão
                dragao = AdotarDragaoSolto(membro, k);
                if (dragao != null)
                {
                    Vincular(membro, dragao);
                    Aviso(membro.getName() + " agora monta o dragão " + dragao.getName() + "!");
                }
                // sangue valiriano: um dragão SELVAGEM perto pode ser domado (se o reino ainda tem vaga)
                else if (noReino < MAX_DRAGOES_POR_REINO && (dragao = DomarSelvagem(membro)) != null)
                {
                    Interno.DefinirReino(dragao, k);
                    EsquecerDragoesDe(k);
                    Vincular(membro, dragao, "domou um dragão selvagem");
                    noReino++;
                    Aviso(membro.getName() + " domou o dragão selvagem " + dragao.getName() + "!");
                }
            }
        }

        /// <summary>
        /// Na guerra, dragão de CRIANÇA (que não pode montar) passa para um adulto da família sem dragão.
        /// Antes esses dragões ficavam parados no Fosso a guerra inteira: era por isso que casas com reis
        /// crianças (os Verdes) não atacavam com dragão. A criança pode ganhar outro dragão no futuro.
        /// </summary>
        static void Regencia(Kingdom k, List<Actor> realeza)
        {
            bool guerra = false;
            try { guerra = k.getWars(false).Any(); } catch { }
            if (!guerra) return;
            foreach (Actor crianca in realeza)
            {
                if (crianca.isAdult() || !TemDragao(crianca, out Actor dragao)) continue;
                if (EstagioDe(dragao) < Estagio.Jovem) continue; // filhote não aguenta cavaleiro de qualquer jeito
                Actor adulto = null;
                foreach (Actor a in realeza)
                    if (a.isAdult() && !TemDragao(a, out _)) { adulto = a; break; } // o rei vem primeiro na lista
                if (adulto == null) return; // nenhum adulto livre: o dragão espera
                long idc = Interno.Id(crianca);
                Cavalgada.Esquecer(idc);
                _dragoes.Remove(idc);
                _idDoDragao.Remove(idc);
                Linhagem.JaTeve.Remove(idc); // a criança pode ter um dragão próprio quando crescer
                Vincular(adulto, dragao, "assumiu na guerra");
                Aviso(adulto.getName() + " assume o dragão " + dragao.getName() + " na guerra: " +
                      crianca.getName() + " é pequeno(a) demais para montar.");
            }
        }

        public static void Vincular(Actor dono, Actor dragao, string como = "reivindicou")
        {
            Historico.Registrar(dragao, dono, como);
            Arvore.AnotarDragao(dono, dragao);
            Linhagem.JaTeve.Add(dono.getID());
            _dragoes[dono.getID()] = dragao;
            _donoDoDragao[dragao.getID()] = dono;
            _ultimoDono[dragao.getID()] = dono.getID(); // lembrado mesmo depois que o cavaleiro morre
            _idDoDragao[dono.getID()] = dragao.getID();
        }

        // dono (id) -> número do dragão dele, guardado na hora do vínculo.
        // O jogo REAPROVEITA o boneco de quem morreu para outra pessoa (mesmo objeto, número novo):
        // sem conferir os números, o dragão de uma Targaryen morta passava a "ser" de um estranho qualquer.
        static readonly Dictionary<long, long> _idDoDragao = new Dictionary<long, long>();

        /// <summary>O dono e o dragão ainda são os mesmos bonecos do vínculo (nenhum morreu e foi reaproveitado)?</summary>
        // Todas as leituras de número aqui usam Interno.Id: boneco destruído pelo jogo dá erro no getID()
        // (foi o erro "Erro ao desenhar dragão ... DonoDe" que desligou o visual na v1.6/1.7).
        static bool ParValido(long idDono, Actor dono, Actor dragao)
        {
            if (dono == null || dragao == null || !dono.isAlive() || !dragao.isAlive()) return false;
            if (Interno.Id(dono) != idDono) return false; // o boneco do dono virou outra pessoa (ou foi destruído)
            return _idDoDragao.TryGetValue(idDono, out long idDragao) && Interno.Id(dragao) == idDragao;
        }

        /// <summary>Dono atual do dragão, ou null (sem dono, morto ou boneco reaproveitado).</summary>
        public static Actor DonoDe(Actor dragao)
        {
            long idDragao = Interno.Id(dragao);
            if (idDragao < 0 || !_donoDoDragao.TryGetValue(idDragao, out Actor dono) || dono == null) return null;
            long idDono = Interno.Id(dono);
            if (idDono < 0) return null;
            return ParValido(idDono, dono, dragao) && _dragoes.TryGetValue(idDono, out Actor d) && d == dragao ? dono : null;
        }

        public static bool TemDragao(Actor membro, out Actor dragao)
        {
            long id = Interno.Id(membro);
            if (id >= 0 && _dragoes.TryGetValue(id, out dragao) && ParValido(id, membro, dragao))
                return true;
            dragao = null;
            return false;
        }

        /// <summary>Targaryen legítimo do reino que nunca teve dragão: primeiro o rei, depois os filhos dele, depois os outros.</summary>
        static Actor QuemNuncaTeve(Kingdom k)
        {
            Actor rei = k.king, melhor = null;
            int prioridade = int.MaxValue;
            var filhosDoRei = new HashSet<Actor>();
            if (rei != null) foreach (Actor f in rei.getChildren(false)) filhosDoRei.Add(f);
            foreach (Actor a in k.getUnits())
            {
                if (a == null || !a.isAlive() || a.asset == null || a.asset.id == "dragon") continue;
                if (!a.hasTrait(TRAIT_ID) || !Linhagem.EhLegitimo(a)) continue;
                if (Linhagem.JaTeve.Contains(a.getID()) || TemDragao(a, out _)) continue;
                int p = a == rei ? 0 : (filhosDoRei.Contains(a) ? 1 : 2);
                if (!a.isAdult()) p += 3; // adultos antes das crianças
                if (p < prioridade) { prioridade = p; melhor = a; }
            }
            return melhor;
        }

        /// <summary>Se a casa tem menos de 5 dragões, nasce um para um Targaryen que ainda não teve.
        /// O primeiro dragão da casa já nasce adulto; os seguintes nascem filhotes no Fosso.</summary>
        static readonly Dictionary<long, float> _proximoNascimento = new Dictionary<long, float>();
        static void NascerParaQuemNuncaTeve(Kingdom k)
        {
            if (_proximoNascimento.TryGetValue(k.getID(), out float quando) && Tempo.Agora < quando) return;
            _proximoNascimento[k.getID()] = Tempo.Agora + 10f;
            int noReino = ContarDragoes(k);
            if (noReino >= MAX_DRAGOES_POR_REINO) return;
            Actor quem = QuemNuncaTeve(k);
            if (quem == null) return;
            bool adulto = noReino == 0;
            WorldTile onde = Toca.Local(k) ?? quem.current_tile;
            Actor d = NovoDragao(onde, k, adulto, GenesDragao.Aleatorio());
            if (d == null) return;
            if (!adulto) _proximaCria[d.getID()] = Tempo.Agora + ESPERA_CRIA;
            Vincular(quem, d, "nasceu para ele(a)");
            Aviso(adulto ? quem.getName() + " agora monta o dragão " + d.getName() + "!"
                         : "Um ovo chocou no Fosso: " + d.getName() + " é o dragão de " + quem.getName() + "!");
        }

        public static List<Actor> DragoesDe(Kingdom k) => DragoesDoReino(k);

        static readonly Dictionary<long, List<Actor>> _dragoesPorReino = new Dictionary<long, List<Actor>>();
        static void EsquecerDragoesDe(Kingdom k) { if (k != null) _dragoesPorReino.Remove(k.getID()); }

        /// <summary>Dragões do reino; a lista é guardada e refeita no máximo uma vez por ciclo.</summary>
        static List<Actor> DragoesDoReino(Kingdom k)
        {
            if (_dragoesPorReino.TryGetValue(k.getID(), out var pronta)) return pronta;
            var l = new List<Actor>();
            _dragoesPorReino[k.getID()] = l;
            foreach (Actor u in k.getUnits())
                if (u != null && u.isAlive() && u.asset != null && u.asset.id == "dragon") l.Add(u);
            return l;
        }

        static int ContarDragoes(Kingdom k) => DragoesDoReino(k).Count;

        /// <summary>Procura um dragão sem cavaleiro: primeiro no próprio reino, depois em qualquer casa Targaryen
        /// (até a inimiga), num raio de 80 casas. Quem toma o dragão o leva para o seu reino.</summary>
        public static Actor AdotarDragaoSolto(Actor quem, Kingdom k)
        {
            // dragão do próprio reino: vai para o HERDEIRO certo (não para o primeiro que aparecer)
            foreach (Actor d in DragoesDoReino(k))
                if (Livre(d) && HerdeiroDoDragao(d, k) == quem) return d;
            WorldTile aqui = quem != null ? quem.current_tile : null;
            if (aqui == null) return null;
            foreach (Kingdom outro in World.world.kingdoms.list)
            {
                if (outro == null || outro == k || !outro.isAlive() || !Danca.EhCasaTargaryen(outro)) continue;
                foreach (Actor d in DragoesDoReino(outro))
                {
                    if (!Livre(d) || d.current_tile == null) continue;
                    int dx = d.current_tile.x - aqui.x, dy = d.current_tile.y - aqui.y;
                    if (dx * dx + dy * dy > 80 * 80) continue;
                    Interno.DefinirReino(d, k);
                    EsquecerDragoesDe(k); EsquecerDragoesDe(outro);
                    Historico.Registrar(d, quem, "tomou de " + outro.name);
                    LogInfo(quem.getName() + " tomou o dragão " + d.getName() + " de " + outro.name + "!");
                    return d;
                }
            }
            return null;
        }

        // dragão (id) -> último cavaleiro (id), para os filhos dele herdarem o dragão
        static readonly Dictionary<long, long> _ultimoDono = new Dictionary<long, long>();

        /// <summary>
        /// Quem deve herdar o dragão sem cavaleiro, entre os adultos da família no reino que ainda não têm dragão:
        /// 1) filhos do último cavaleiro; 2) irmãos dele; 3) o rei; 4) outros Targaryen (mais velhos primeiro);
        /// 5) por último, um Snow. Antes ia para quem pedisse primeiro: Sunfyre teve 5 donos numa partida.
        /// </summary>
        static Actor HerdeiroDoDragao(Actor d, Kingdom k)
        {
            _ultimoDono.TryGetValue(Interno.Id(d), out long antigo);
            long a1 = 0, a2 = 0;
            Actor velho = null;
            if (antigo > 0) try { velho = World.world.units.get(antigo); } catch { }
            if (velho != null) Interno.Pais(velho, out a1, out a2); // pais do antigo cavaleiro (para achar irmãos)
            Actor melhor = null;
            int melhorP = int.MaxValue, melhorIdade = -1;
            foreach (Actor a in k.getUnits())
            {
                if (a == null || !a.isAlive() || a.asset == null || a.asset.id == "dragon" || !a.isAdult()) continue;
                bool legitimo = a.hasTrait(TRAIT_ID) && Linhagem.EhLegitimo(a);
                if (!legitimo && !Linhagem.EhBastardo(a)) continue;
                if (TemDragao(a, out _)) continue;
                Interno.Pais(a, out long p1, out long p2);
                int p;
                if (antigo > 0 && (p1 == antigo || p2 == antigo)) p = 0;                       // filho
                else if (a1 > 0 && (p1 == a1 || p2 == a1 || (a2 > 0 && (p1 == a2 || p2 == a2)))) p = 1; // irmão
                else if (a == k.king) p = 2;
                else p = 3;
                if (!legitimo) p += 10; // Snow só se não houver Targaryen legítimo
                int idade = a.getAge();
                if (p < melhorP || (p == melhorP && idade > melhorIdade)) { melhorP = p; melhorIdade = idade; melhor = a; }
            }
            return melhor;
        }

        public static float CHANCE_DOMAR = 0.3f; // a cada ciclo (2 s), com o dragão selvagem a até 10 casas
        static List<Actor> _selvagens; // refeita uma vez por ciclo

        /// <summary>Dragão selvagem (sem reino civilizado), jovem ou adulto, a até 10 casas de quem quer domar.</summary>
        static Actor DomarSelvagem(Actor quem)
        {
            if (quem == null || quem.current_tile == null || CHANCE_DOMAR <= 0f) return null;
            if (_selvagens == null)
            {
                _selvagens = new List<Actor>();
                foreach (Actor u in World.world.units.getSimpleList())
                    if (u != null && u.isAlive() && u.asset != null && u.asset.id == "dragon" && AlvoDragao.ReinoDoDragao(u) == null)
                        _selvagens.Add(u);
            }
            foreach (Actor d in _selvagens)
            {
                if (d == null || !d.isAlive() || d.current_tile == null || AlvoDragao.ReinoDoDragao(d) != null) continue;
                if (EstagioDe(d) < Estagio.Jovem) continue;
                int dx = d.current_tile.x - quem.current_tile.x, dy = d.current_tile.y - quem.current_tile.y;
                if (dx * dx + dy * dy > 10 * 10) continue;
                if (UnityEngine.Random.value > CHANCE_DOMAR) return null; // tentou e não conseguiu desta vez
                return d;
            }
            return null;
        }

        static bool Livre(Actor d)
        {
            if (DonoDe(d) != null) return false;
            return EstagioDe(d) >= Estagio.Jovem; // filhote ainda não aguenta cavaleiro
        }

        static Actor NovoDragao(WorldTile tile, Kingdom k, bool adulto, GenesDragao genes)
        {
            if (adulto) tile = Toca.Local(k) ?? tile; // dragões novos nascem no Fosso
            if (tile == null) return null;
            EsquecerDragoesDe(k);
            Actor d = World.world.units.spawnNewUnit("dragon", tile, true, true, 0f, null, false, adulto);
            if (d == null) return null;
            Interno.DefinirReino(d, k);
            BancoGenes.Definir(d, genes);
            d.setName(NOMES_DRAGOES[UnityEngine.Random.Range(0, NOMES_DRAGOES.Length)], true);
            return d;
        }

        static void Acompanhar(Actor dragao, Actor dono, Kingdom k)
        {
            Interno.DefinirReino(dragao, k);
            WorldTile alvo = dono.current_tile, onde = dragao.current_tile;
            if (alvo == null || onde == null) return;
            int dx = alvo.x - onde.x, dy = alvo.y - onde.y;
            if (dx * dx + dy * dy > 25 * 25) dragao.moveTo(alvo);
        }

        // ---------------- crescimento ----------------
        static void CrescerDragoes(Kingdom k)
        {
            foreach (Actor d in DragoesDoReino(k))
            {
                BancoGenes.Obter(d);
                Estagio e = EstagioDe(d);
                if (_estagioVisto.TryGetValue(d.getID(), out Estagio antes) && antes == e) continue;
                _estagioVisto[d.getID()] = e;
                if (e >= Estagio.Jovem && !d.hasTrait("strong")) d.addTrait("strong", false);
                if (e >= Estagio.Adulto && !d.hasTrait("tough")) d.addTrait("tough", false);
                PintorDragao.LimparCache(d.getID()); // desenho novo, maior
            }
        }

        // ---------------- procriação ----------------
        static void Procriar(Kingdom k)
        {
            var adultos = new List<Actor>();
            foreach (Actor d in DragoesDoReino(k))
                if (EstagioDe(d) >= Estagio.Adulto && Tempo.Agora >= ProximaCria(d)) adultos.Add(d);
            int total = ContarDragoes(k);

            for (int i = 0; i < adultos.Count && total < MAX_DRAGOES_POR_REINO; i++)
            {
                for (int j = i + 1; j < adultos.Count; j++)
                {
                    Actor a = adultos[i], b = adultos[j];
                    if (Tempo.Agora < ProximaCria(a) || Tempo.Agora < ProximaCria(b)) continue;
                    WorldTile ta = a.current_tile, tb = b.current_tile;
                    if (ta == null || tb == null) continue;
                    int dx = ta.x - tb.x, dy = ta.y - tb.y;
                    if (dx * dx + dy * dy > 20 * 20) continue;
                    if (UnityEngine.Random.value > CHANCE_CRIA) continue;

                    GenesDragao filho = GenesDragao.Cruzar(BancoGenes.Obter(a), BancoGenes.Obter(b));
                    Actor cria = NovoDragao(ta, k, false, filho);
                    if (cria == null) continue;
                    _proximaCria[a.getID()] = Tempo.Agora + ESPERA_CRIA;
                    _proximaCria[b.getID()] = Tempo.Agora + ESPERA_CRIA;
                    _proximaCria[cria.getID()] = Tempo.Agora + ESPERA_CRIA;
                    total++;
                    Actor herdeiro = QuemNuncaTeve(k);
                    if (herdeiro != null)
                    {
                        Vincular(herdeiro, cria, "nasceu para ele(a)");
                        Aviso(cria.getName() + " nasceu no Fosso para " + herdeiro.getName() + "!");
                    }
                    LogInfo("Nasceu " + cria.getName() + ", filhote de " + a.getName() + " e " + b.getName() +
                            " (geração " + filho.geracao + ")!");
                    break;
                }
            }
        }

        static float ProximaCria(Actor d) => _proximaCria.TryGetValue(d.getID(), out float t) ? t : 0f;

        // ---------------- nomes e limpeza ----------------
        // ---------------- troca de mundo ----------------
        /// <summary>Grava linhagem e genes do mundo atual na hora (não em segundo plano).</summary>
        public static void SalvarAgora()
        {
            Arquivo.NaHora = true;
            try { BancoGenes.SalvarSeMudou(true); Linhagem.Salvar(_dragoes); }
            finally { Arquivo.NaHora = false; }
        }

        /// <summary>Esquece tudo do mundo que fechou: os números dos bonecos se repetem no próximo mundo.</summary>
        public static void ZerarMundo()
        {
            _dragoes.Clear(); _donoDoDragao.Clear(); _idDoDragao.Clear(); _proximaCria.Clear(); _estagioVisto.Clear();
            _renomeados.Clear(); _semImunidade.Clear(); _proximoNascimento.Clear(); _dragoesPorReino.Clear(); _ultimoDono.Clear();
            Toca.Zerar();
            Tempo.Zerar(); // outro mundo: o relógio do mundo recomeça
            Cavalgada.Zerar();
            Danca.Zerar();
            GuerraDragao.Zerar();
            Interno.ZerarLados();
            Estrategia.Zerar();
            Rivais.Zerar();
            Familia.Zerar();
            Casos.Zerar();
            Socorro.Zerar();
            Casamento.Zerar();
            PintorDragao.ZerarMundo();
            PatchDragao.Zerar();
            Marcador.Esconder();
            Sucessao.Zerar();
        }

        void NomeValiriano(Actor a)
        {
            long id = a.getID();
            if (_renomeados.Contains(id)) return;
            _renomeados.Add(id);
            string atual = Linhagem.PrimeiroNome(a.getName());
            if (Array.IndexOf(NOMES_HOMENS, atual) >= 0 || Array.IndexOf(NOMES_MULHERES, atual) >= 0) return;
            string[] lista = Interno.EhMulher(a) ? NOMES_MULHERES : NOMES_HOMENS;
            a.setName(lista[UnityEngine.Random.Range(0, lista.Length)] + " " + Linhagem.SobrenomeAtual(a), true);
        }

        static void LimparMortos()
        {
            var donos = new List<long>();
            foreach (var par in _dragoes)
            {
                Actor dn = null;
                if (_idDoDragao.TryGetValue(par.Key, out long idD)) _donoDoDragao.TryGetValue(idD, out dn);
                // vínculo acaba se o dono ou o dragão morreu, ou se algum boneco foi reaproveitado pelo jogo
                if (!ParValido(par.Key, dn, par.Value)) donos.Add(par.Key);
            }
            foreach (long id in donos)
            {
                Cavalgada.Esquecer(id);
                _dragoes.TryGetValue(id, out Actor d);
                // o dragão já foi tomado por outro montador (vínculo novo e válido)? então não mexe no registro dele
                // (Interno.Id: os bonecos aqui podem já ter sido destruídos pelo jogo)
                bool outroDono = false;
                if (_idDoDragao.TryGetValue(id, out long idDragao)
                    && _donoDoDragao.TryGetValue(idDragao, out Actor atual))
                {
                    long idAtual = Interno.Id(atual);
                    outroDono = idAtual >= 0 && idAtual != id
                        && _dragoes.TryGetValue(idAtual, out Actor dAtual) && ParValido(idAtual, atual, dAtual)
                        && Interno.Id(dAtual) == idDragao;
                }
                if (_idDoDragao.ContainsKey(id) && !outroDono)
                {
                    // usa o número guardado: o boneco do dragão pode já ser outro dragão
                    bool dragaoVivo = d != null && d.isAlive() && Interno.Id(d) == idDragao;
                    Historico.Encerrar(idDragao, dragaoVivo ? "morreu" : "o dragão morreu");
                    _donoDoDragao.Remove(idDragao);
                    if (!dragaoVivo) PintorDragao.LimparCache(idDragao); // libera a memória do dragão morto
                }
                _dragoes.Remove(id);
                _idDoDragao.Remove(id);
            }
        }
    }
}
