using System;
using System.Collections.Generic;
using UnityEngine;

namespace CasaTargaryen
{
    public enum TipoMissao { Interceptar, Defender, CacarRei, Castelo, Porto, Quartel, Terror, Recuar, Batalha }

    /// <summary>Uma missão de guerra de um dragão montado: o alvo e o andamento dos rasantes.</summary>
    public class Missao
    {
        public TipoMissao tipo;
        public Actor dragao, dono;
        public Actor alvoAtor;          // rei inimigo ou dragão inimigo (alvos que se mexem)
        public Building alvoPredio;     // porto, castelo, quartel, casa
        public City cidade;             // cidade do alvo (para o aviso)
        public Vector2 alvo;            // onde está o alvo agora
        public Vector2 inicio, fim;     // linha do rasante atual
        public bool emRasante;          // false = voando até o começo da linha
        public int passadas;
        public float desde, proximoFogo, limite; // limite: até quando a missão vale (depende da distância)
        public long idDragao, idDono;   // o jogo recicla bonecos: confere se ainda são os mesmos
        public int faixa;               // qual das 3 casas da faixa de fogo recebe o próximo jato
        public float proximoCancelar;   // quando segurar de novo o comportamento do jogo
        public bool golpeou;            // já deu o golpe principal nesta passada
        public float relogio;           // tempo do mundo que esta missão já viveu (jatos e esperas usam ele)
    }

    /// <summary>
    /// Inteligência de guerra dos dragões montados.
    /// A cada missão o cavaleiro avalia o campo de batalha e escolhe o alvo que mais vale a pena agora:
    ///  - INTERCEPTAR um dragão inimigo (se o nosso aguenta a briga) - o duelo da Dança acontece quando chegam perto;
    ///  - DEFENDER uma cidade nossa ameaçada, atacando o exército inimigo que está em volta dela;
    ///  - CAÇAR O REI inimigo onde ele estiver;
    ///  - queimar o CASTELO (salão do governante) da capital inimiga;
    ///  - queimar os PORTOS (corta barcos de transporte, comércio e pesca);
    ///  - queimar os QUARTÉIS (menos soldados novos);
    ///  - TERROR: rasantes sobre as casas da cidade que o reino está atacando (só em ataque total).
    /// O peso de cada alvo muda com a postura do reino (ataque total, cauteloso, defesa), a distância,
    /// se outro dragão da casa já está nele, e a força do dragão. Dragão muito ferido RECUA para o Fosso.
    /// O ataque é feito em RASANTES: o dragão mergulha numa linha reta sobre o alvo cuspindo fogo,
    /// passa do alvo, faz a curva e volta (até 3 passadas), e depois escolhe o próximo alvo.
    /// O fogo só cai em casas com inimigo (AlvoDragao.cs), então ele não queima o próprio povo.
    /// </summary>
    public static class GuerraDragao
    {
        public static float VEL_VIAGEM = 12f;    // casas por segundo indo até o alvo
        public static float VEL_RASANTE = 13f;   // casas por segundo no mergulho
        public static int COMPRIMENTO = 13;      // casas antes e depois do alvo em cada rasante
        public static int PASSADAS = 4;         // rasantes por alvo antes de escolher outro
        // sem ALCANCE: antes era 160 casas e, em mapas grandes como Westeros, nenhum alvo era achado

        static readonly Dictionary<long, Missao> _missoes = new Dictionary<long, Missao>();      // dragão -> missão
        static readonly Dictionary<long, float> _descanso = new Dictionary<long, float>();        // dragão -> até quando descansa
        static readonly Dictionary<long, float> _ultimoAviso = new Dictionary<long, float>();

        public static bool EmMissao(Actor d) { long id = Interno.Id(d); return id >= 0 && _missoes.ContainsKey(id); }

        public static void Cancelar(Actor d) { long id = Interno.Id(d); if (id >= 0) _missoes.Remove(id); }

        public static void Zerar() { _missoes.Clear(); _descanso.Clear(); _ultimoAviso.Clear(); }

        static Vector2 Pos(WorldTile t) => new Vector2(t.posV3.x, t.posV3.y);

        static bool EmGuerra(Kingdom k, Kingdom o)
        {
            if (k == null || o == null || o == k || !o.isAlive()) return false;
            try { return k.isInWarWith(o); } catch { return false; }
        }

        static float Vida(Actor a)
        {
            try { return a.getHealth() / (float)Mathf.Max(1, a.getMaxHealth()); } catch { return 1f; }
        }

        /// <summary>Força do dragão: tamanho pela fase de vida e quanto de vida ainda tem.</summary>
        static float Forca(Actor d) => PintorDragao.FatorEstagio(ModClass.EstagioDe(d)) * (.4f + .6f * Vida(d));

        // ---------------- decisão (a cada 2 s, chamada pela Cavalgada) ----------------
        /// <summary>O cavaleiro montado na guerra decide o que fazer. true = o dragão está numa missão.</summary>
        public static bool Comandar(Actor dono, Actor dragao, Kingdom k)
        {
            long id = Interno.Id(dragao);
            if (id < 0) return false;
            if (_missoes.TryGetValue(id, out Missao m))
            {
                if (AindaValida(m)) return true;
                _missoes.Remove(id);
            }
            // descansando no Fosso depois de recuar: fica lá (antes voltava para a guerra na hora, ainda ferido)
            if (_descanso.TryGetValue(id, out float ate) && Tempo.Agora < ate) return Vida(dragao) < 0.6f;

            // muito ferido: volta para o Fosso para não morrer à toa
            if (Vida(dragao) < 0.3f)
            {
                WorldTile toca = Toca.Local(k);
                if (toca != null && dragao.current_tile != null)
                {
                    Comecar(new Missao { tipo = TipoMissao.Recuar, dragao = dragao, dono = dono, alvo = Pos(toca) });
                    _descanso[id] = Tempo.Agora + 60f;
                    return true;
                }
                return false;
            }

            Missao nova;
            try { nova = EscolherAlvo(dono, dragao, k); }
            catch (Exception e)
            {
                if (!_avisouErro) { _avisouErro = true; ModClass.Erro("Erro na escolha de alvo do dragão: " + e); }
                return false;
            }
            if (nova == null)
            {
                // diz no log por que o dragão não achou missão (no máximo 1 vez por minuto por dragão)
                if (!_semAlvoLog.TryGetValue(id, out float t) || Time.time - t > 60f)
                {
                    _semAlvoLog[id] = Time.time;
                    ModClass.Info(dragao.getName() + " não achou alvo de guerra: " + _reinosEmGuerra + " reino(s) em guerra, " + _candidatos + " alvo(s) possíveis.");
                }
                return false;
            }
            Comecar(nova);
            return true;
        }

        static bool _avisouErro;
        static int _reinosEmGuerra, _candidatos;
        static readonly Dictionary<long, float> _semAlvoLog = new Dictionary<long, float>();

        static bool AindaValida(Missao m)
        {
            if (m.dragao == null || !m.dragao.isAlive() || m.dono == null || !m.dono.isAlive()) return false;
            // boneco reciclado pelo jogo (virou outra criatura): a missão acaba
            if (Interno.Id(m.dragao) != m.idDragao || Interno.Id(m.dono) != m.idDono) return false;
            if (m.dragao.current_tile == null) return false;
            if (!Cavalgada.EstaMontado(m.dono)) return false;
            if (Tempo.Agora > m.limite) return false; // demorou demais (antes eram 90 s fixos: o dragão desistia no meio da viagem)
            switch (m.tipo)
            {
                case TipoMissao.Interceptar:
                case TipoMissao.CacarRei:
                case TipoMissao.Batalha: // o soldado-alvo morreu: acaba e já escolhe o próximo (replanejamento na hora)
                    return m.alvoAtor != null && m.alvoAtor.isAlive();
                case TipoMissao.Castelo:
                case TipoMissao.Porto:
                case TipoMissao.Quartel:
                case TipoMissao.Terror:
                    try { return m.alvoPredio != null && m.alvoPredio.isUsable(); } catch { return false; }
                default:
                    return true;
            }
        }

        class Candidato { public Missao m; public float nota; }

        static Missao EscolherAlvo(Actor dono, Actor dragao, Kingdom k)
        {
            WorldTile aqui = dragao.current_tile;
            if (aqui == null) return null;
            Vector2 p0 = Pos(aqui);
            Plano plano = Estrategia.PlanoDe(k);
            Postura postura = plano != null ? plano.postura : Postura.AtaqueCauteloso;
            float minhaForca = Forca(dragao);
            var lista = new List<Candidato>();

            void Add(TipoMissao tipo, float baseNota, Vector2 onde, Actor ator, Building predio, City cidade)
            {
                float dist = Vector2.Distance(p0, onde); // sem limite: o dragão enxerga o mapa inteiro
                float nota = baseNota - dist / 12f + UnityEngine.Random.Range(0f, 10f); // distância pesa, mas não impede
                // outro dragão da casa já está nesse alvo: espalha os ataques
                foreach (Missao outra in _missoes.Values)
                    if (outra.dragao != dragao && ((ator != null && outra.alvoAtor == ator) || (predio != null && outra.alvoPredio == predio)))
                        nota -= 30f;
                lista.Add(new Candidato
                {
                    nota = nota,
                    m = new Missao { tipo = tipo, dragao = dragao, dono = dono, alvoAtor = ator, alvoPredio = predio, cidade = cidade, alvo = onde }
                });
            }

            _reinosEmGuerra = 0;
            Actor melhorGuerreiro = null;
            float melhorGuerreiroD2 = float.MaxValue;
            foreach (Kingdom o in World.world.kingdoms.list)
            {
                if (!EmGuerra(k, o)) continue;
                _reinosEmGuerra++;

                // dragões inimigos, o rei inimigo e o exército inimigo mais perto (batalha em campo aberto)
                foreach (Actor u in o.getUnits())
                {
                    if (u == null || !u.isAlive() || u.current_tile == null) continue;
                    if (u.asset != null && u.asset.id == "dragon")
                    {
                        float dele = Forca(u);
                        if (minhaForca >= dele * 0.8f) // só vai se aguenta a briga
                            Add(TipoMissao.Interceptar, 100f + (minhaForca - dele) * 20f, Pos(u.current_tile), u, null, null);
                        continue;
                    }
                    if (!u.isWarrior()) continue;
                    float d2 = (Pos(u.current_tile) - p0).sqrMagnitude;
                    if (d2 < melhorGuerreiroD2) { melhorGuerreiroD2 = d2; melhorGuerreiro = u; }
                }
                Actor rei = o.king;
                if (rei != null && rei.isAlive() && rei.current_tile != null)
                    Add(TipoMissao.CacarRei, postura == Postura.AtaqueTotal ? 95f : postura == Postura.AtaqueCauteloso ? 65f : 30f,
                        Pos(rei.current_tile), rei, null, rei.city);

                // construções das cidades inimigas
                foreach (City c in o.cities)
                {
                    if (c == null) continue;
                    bool capital = c == o.capital;
                    bool barcos = false;
                    try { barcos = c.hasTransportBoats(); } catch { }
                    Predios(c, "type_hall", b => Add(TipoMissao.Castelo, (capital ? 70f : 40f) * Peso(postura, .9f, 1.2f), Pos(b.current_tile), null, b, c));
                    Predios(c, "type_docks", b => Add(TipoMissao.Porto, (barcos ? 70f : 50f) * Peso(postura, 1f, 1f), Pos(b.current_tile), null, b, c));
                    Predios(c, "type_barracks", b => Add(TipoMissao.Quartel, 50f * Peso(postura, 1f, 1.1f), Pos(b.current_tile), null, b, c));
                    if (postura == Postura.AtaqueTotal && plano != null && c == plano.alvo)
                        Predios(c, "type_house", b => Add(TipoMissao.Terror, 40f, Pos(b.current_tile), null, b, c), 4);
                }
            }

            // defesa: o dragão conhece o REINO INTEIRO. Para cada cidade nossa, conta os inimigos em volta
            // (guerreiros e dragões) e cria uma missão de defesa. Quanto mais inimigos, e se for a capital, mais urgente.
            foreach (var amea in Ameacas(k, 25))
            {
                float baseNota = (postura == Postura.Defesa ? 110f : 75f) + Mathf.Min(60f, amea.qtd * 4f)
                                 + (amea.cidade == k.capital ? 25f : 0f) + (amea.dragoes > 0 ? 30f : 0f);
                Add(TipoMissao.Defender, baseNota, Pos(amea.maisPerto.current_tile), amea.maisPerto, null, amea.cidade);
            }

            // BATALHA: o exército inimigo mais perto do dragão (até 45 casas), lutando em campo aberto.
            // Antes não existia esse alvo: numa batalha longe das cidades o dragão ficava parado no ar em cima dela.
            if (melhorGuerreiro != null && melhorGuerreiroD2 <= 45f * 45f)
            {
                int juntos = ContarPerto(k, melhorGuerreiro.current_tile, 8); // quantos inimigos em volta dele
                Add(TipoMissao.Batalha, 90f + Mathf.Min(40f, juntos * 3f), Pos(melhorGuerreiro.current_tile), melhorGuerreiro, null, melhorGuerreiro.city);
            }

            _candidatos = lista.Count;
            Candidato melhor = null;
            foreach (Candidato c in lista) if (melhor == null || c.nota > melhor.nota) melhor = c;
            return melhor?.m;
        }

        // na defesa os alvos de ataque valem menos; no ataque total, mais
        static float Peso(Postura p, float cauteloso, float total) =>
            p == Postura.Defesa ? .6f : p == Postura.AtaqueTotal ? total : cauteloso;

        /// <summary>Chama acao para cada construção de um tipo na cidade (no máximo 'max').</summary>
        static void Predios(City c, string tipo, Action<Building> acao, int max = 2)
        {
            try
            {
                if (c.buildings_dict_type == null || !c.buildings_dict_type.TryGetValue(tipo, out List<Building> l) || l == null) return;
                int n = 0;
                foreach (Building b in l)
                {
                    if (b == null || b.current_tile == null || !b.isUsable()) continue;
                    acao(b);
                    if (++n >= max) break;
                }
            }
            catch { }
        }

        class Ameaca { public City cidade; public Actor maisPerto; public int qtd, dragoes, melhorD = int.MaxValue; }

        /// <summary>
        /// Todas as cidades do reino com inimigos em volta (até 'raio' casas), numa só passada pelos inimigos.
        /// Guerreiros e dragões inimigos contam; o alvo da defesa é o inimigo mais perto do centro da cidade.
        /// </summary>
        static List<Ameaca> Ameacas(Kingdom k, int raio)
        {
            var porCidade = new Dictionary<City, Ameaca>();
            var centros = new List<KeyValuePair<City, WorldTile>>();
            foreach (City c in k.cities)
            {
                WorldTile t = null;
                try { t = c?.getTile(false); } catch { }
                if (t != null) centros.Add(new KeyValuePair<City, WorldTile>(c, t));
            }
            if (centros.Count == 0) return new List<Ameaca>();
            int r2 = raio * raio;
            foreach (Kingdom o in World.world.kingdoms.list)
            {
                if (!EmGuerra(k, o)) continue;
                foreach (Actor u in o.getUnits())
                {
                    if (u == null || !u.isAlive() || u.current_tile == null) continue;
                    bool dragao = u.asset != null && u.asset.id == "dragon";
                    if (!dragao && !u.isWarrior()) continue;
                    foreach (var par in centros)
                    {
                        int dx = u.current_tile.x - par.Value.x, dy = u.current_tile.y - par.Value.y;
                        int d2 = dx * dx + dy * dy;
                        if (d2 > r2) continue;
                        if (!porCidade.TryGetValue(par.Key, out Ameaca a)) porCidade[par.Key] = a = new Ameaca { cidade = par.Key };
                        a.qtd++;
                        if (dragao) a.dragoes++;
                        if (d2 < a.melhorD) { a.melhorD = d2; a.maisPerto = u; }
                    }
                }
            }
            return new List<Ameaca>(porCidade.Values);
        }

        /// <summary>Quantos guerreiros inimigos (em guerra com k) estão a até 'raio' casas do centro.</summary>
        static int ContarPerto(Kingdom k, WorldTile centro, int raio)
        {
            if (centro == null) return 0;
            int n = 0, r2 = raio * raio;
            foreach (Kingdom o in World.world.kingdoms.list)
            {
                if (!EmGuerra(k, o)) continue;
                foreach (Actor u in o.getUnits())
                {
                    if (u == null || !u.isAlive() || u.current_tile == null || !u.isWarrior()) continue;
                    int dx = u.current_tile.x - centro.x, dy = u.current_tile.y - centro.y;
                    if (dx * dx + dy * dy <= r2) n++;
                }
            }
            return n;
        }

        static Actor InimigoPerto(Kingdom k, WorldTile centro, int raio)
        {
            if (centro == null) return null;
            Actor melhor = null;
            int melhorD = raio * raio;
            foreach (Kingdom o in World.world.kingdoms.list)
            {
                if (!EmGuerra(k, o)) continue;
                foreach (Actor u in o.getUnits())
                {
                    if (u == null || !u.isAlive() || u.current_tile == null || !u.isWarrior()) continue;
                    int dx = u.current_tile.x - centro.x, dy = u.current_tile.y - centro.y;
                    int d2 = dx * dx + dy * dy;
                    if (d2 < melhorD) { melhorD = d2; melhor = u; }
                }
            }
            return melhor;
        }

        // ---------------- execução ----------------
        static void Comecar(Missao m)
        {
            long id = Interno.Id(m.dragao);
            if (id < 0 || m.dragao.current_tile == null) return;
            m.idDragao = id;
            m.idDono = Interno.Id(m.dono);
            m.alvo = NoMapa(m.alvo);
            m.desde = Tempo.Agora;
            m.passadas = 0;
            // tempo para chegar (pela distância) + tempo para os rasantes, com folga
            float distancia = Vector2.Distance(Pos(m.dragao.current_tile), m.alvo);
            m.limite = Tempo.Agora + 45f + distancia / VEL_VIAGEM * 1.5f; // tempo do mundo
            Toca.Parar(m.dragao);              // o voo do Fosso não pode brigar com a missão
            try { m.dragao.cancelAllBeh(); m.dragao.setFlying(true); } catch { }
            PrepararRasante(m, Pos(m.dragao.current_tile));
            _missoes[id] = m;
            Avisar(m);
        }

        /// <summary>Monta a linha do próximo rasante: entra pelo lado de onde o dragão está e sai do outro lado.</summary>
        static void PrepararRasante(Missao m, Vector2 deOnde)
        {
            AtualizarAlvo(m);
            Vector2 dir = m.alvo - deOnde;
            if (dir.sqrMagnitude < 1f) dir = UnityEngine.Random.insideUnitCircle;
            dir.Normalize();
            // um pequeno desvio a cada passada: não passa sempre exatamente pela mesma linha
            float ang = UnityEngine.Random.Range(-20f, 20f) * Mathf.Deg2Rad;
            dir = new Vector2(dir.x * Mathf.Cos(ang) - dir.y * Mathf.Sin(ang), dir.x * Mathf.Sin(ang) + dir.y * Mathf.Cos(ang));
            m.inicio = NoMapa(m.alvo - dir * COMPRIMENTO);
            m.fim = NoMapa(m.alvo + dir * COMPRIMENTO);
            m.emRasante = false;
            m.golpeou = false; // nova passada: pode dar o golpe principal de novo
        }

        /// <summary>Segura um ponto dentro do mapa (o rasante passa do alvo e, perto da borda, saía do mapa).</summary>
        static Vector2 NoMapa(Vector2 p)
        {
            float maxX = Mathf.Max(4, MapBox.width - 3), maxY = Mathf.Max(4, MapBox.height - 3);
            return new Vector2(Mathf.Clamp(p.x, 2f, maxX), Mathf.Clamp(p.y, 2f, maxY));
        }

        static void AtualizarAlvo(Missao m)
        {
            try
            {
                if (m.alvoAtor != null && m.alvoAtor.isAlive() && m.alvoAtor.current_tile != null) m.alvo = NoMapa(Pos(m.alvoAtor.current_tile));
                else if (m.alvoPredio != null && m.alvoPredio.current_tile != null) m.alvo = NoMapa(Pos(m.alvoPredio.current_tile));
            }
            catch { }
        }

        /// <summary>Todo quadro (depois do jogo): move os dragões em missão e cospe fogo nos rasantes.</summary>
        public static void Quadro(float dt)
        {
            if (_missoes.Count == 0 || dt <= 0f) return; // pausado: ninguém voa nem queima
            List<long> acabou = null;
            foreach (var par in _missoes)
            {
                Missao m = par.Value;
                try
                {
                    if (!AindaValida(m)) { (acabou ??= new List<long>()).Add(par.Key); continue; }
                    // jogo acelerado: o quadro traz muito tempo do mundo. Divide em passos pequenos (até 8),
                    // senão o dragão pulava várias casas de uma vez sem soltar fogo no caminho
                    int passos = Mathf.Clamp(Mathf.CeilToInt(dt / 0.05f), 1, 8);
                    float sub = dt / passos;
                    bool terminou = false;
                    for (int i = 0; i < passos && !terminou; i++) terminou = Passo(m, sub);
                    if (terminou) (acabou ??= new List<long>()).Add(par.Key);
                }
                catch (Exception e)
                {
                    // um erro encerra só esta missão (antes subia e parava o voo de todos os dragões no quadro)
                    (acabou ??= new List<long>()).Add(par.Key);
                    if (!_avisouQuadro) { _avisouQuadro = true; ModClass.Erro("Erro numa missão de dragão (missão encerrada): " + e); }
                }
            }
            if (acabou == null) return;
            var replanejar = new List<Missao>();
            foreach (long id in acabou)
            {
                if (_missoes.TryGetValue(id, out Missao fim) && fim.tipo != TipoMissao.Recuar) replanejar.Add(fim);
                _missoes.Remove(id);
            }
            // escolhe o PRÓXIMO alvo na hora. Antes o dragão esperava a próxima rodada de decisões da família
            // (~2 s reais = mais de 1 minuto do mundo em x40) parado no ar em cima da batalha.
            int feitos = 0;
            foreach (Missao fim in replanejar)
            {
                if (feitos >= 2) break; // no máximo 2 por quadro (escolher alvo olha o mapa inteiro); os outros, no próximo
                try
                {
                    Actor d = fim.dragao, dono = fim.dono;
                    if (d == null || !d.isAlive() || dono == null || !dono.isAlive()) continue;
                    if (Interno.Id(d) != fim.idDragao || Interno.Id(dono) != fim.idDono || !Cavalgada.EstaMontado(dono)) continue;
                    Kingdom k = d.kingdom;
                    if (k == null || Vida(d) < 0.3f) continue; // ferido: a decisão normal manda recuar
                    Missao nova = EscolherAlvo(dono, d, k);
                    feitos++;
                    if (nova != null) Comecar(nova);
                }
                catch { }
            }
        }

        static bool _avisouQuadro;

        /// <summary>Um quadro da missão. true = terminou.</summary>
        static bool Passo(Missao m, float dt)
        {
            Actor d = m.dragao;
            m.relogio += dt;
            Vector2 agora = d.current_position;
            // o jogo continua tentando comandar o dragão (voar para outro lado, pousar, trocar de animação):
            // a cada 0,5 s cancela isso, senão os dois brigam e a animação reinicia toda hora (pisca)
            if (m.relogio >= m.proximoCancelar)
            {
                m.proximoCancelar = m.relogio + 0.5f;
                try { d.cancelAllBeh(); } catch { }
            }

            // Recuar / interceptar / defender sem rasante: vai direto ao alvo
            if (m.tipo == TipoMissao.Recuar || m.tipo == TipoMissao.Interceptar)
            {
                AtualizarAlvo(m);
                Vector2 novo = Vector2.MoveTowards(agora, m.alvo, VEL_VIAGEM * dt);
                Interno.MoverPara(d, novo);
                // interceptar: ao chegar perto, o duelo da Dança dos Dragões resolve a briga
                return (novo - m.alvo).sqrMagnitude < (m.tipo == TipoMissao.Interceptar ? 36f : 4f);
            }

            if (!m.emRasante)
            {
                // indo até o começo da linha do rasante
                Vector2 novo = Vector2.MoveTowards(agora, m.inicio, VEL_VIAGEM * dt);
                Interno.MoverPara(d, novo);
                if ((novo - m.inicio).sqrMagnitude < 1f)
                {
                    AtualizarAlvo(m);  // o alvo pode ter andado (rei, exército): mira de novo
                    Vector2 dir = (m.alvo - m.inicio).normalized;
                    m.fim = m.alvo + dir * COMPRIMENTO;
                    m.emRasante = true;
                    Mergulho(d, true);
                }
                return false;
            }

            // no rasante: mergulha em linha reta cuspindo fogo no caminho
            Vector2 passo = Vector2.MoveTowards(agora, m.fim, VEL_RASANTE * dt);
            Interno.MoverPara(d, passo);
            if (m.relogio >= m.proximoFogo)
            {
                // um jato por vez, alternando entre os lados da faixa; cada jato queima uma ÁREA (raio 2)
                m.proximoFogo = m.relogio + 0.06f;
                m.faixa = (m.faixa + 1) % 3;
                Fogo(d, passo, (m.fim - m.inicio).normalized, m.faixa - 1, m.faixa == 0);
            }
            // passou por cima do alvo: golpe principal (castelo, porto, quartel, rei...) uma vez por passada
            if (!m.golpeou && (passo - m.alvo).sqrMagnitude < 2.5f * 2.5f)
            {
                m.golpeou = true;
                GolpeNoAlvo(m);
            }
            if ((passo - m.fim).sqrMagnitude < 1f)
            {
                m.passadas++;
                Mergulho(d, false);
                if (m.passadas >= PASSADAS) return true;
                PrepararRasante(m, passo); // faz a curva e volta pelo outro lado
            }
            return false;
        }

        // força do fogo (multiplicada pela fase de vida: filhote 0,55, jovem 0,78, adulto 1, ancião 1,12)
        public static float DANO_PESSOA = 45f;       // por jato, em cada inimigo da área
        public static float DANO_PREDIO = 110f;      // por jato, em cada construção inimiga da área
        public static int RAIO_FOGO = 2;             // casas em volta do jato
        public static float CHANCE_INCENDIO = 0.45f; // chance de cada construção inimiga atingida pegar fogo
        public static float FOGO_NO_CHAO = 0.7f;     // chance de cada casa do mapa na área do jato pegar fogo (o fogo que aparece)
        public static int CHAMAS_POR_JATO = 2;       // chamas que voam e caem em volta, espalhando o incêndio
        public static float CHANCE_PEGAR_FOGO = 0.8f; // chance de cada inimigo atingido por um jato sair pegando fogo

        /// <summary>
        /// Um jato de fogo do rasante: queima uma ÁREA (raio 2) em volta de um dos lados da faixa.
        /// Fere todo inimigo em guerra e as construções inimigas, e põe fogo nelas.
        /// Dentro de uma cidade NOSSA (defendendo) fere só os inimigos, sem incêndio, para não queimar as próprias casas.
        /// Antes cada jato acertava UMA casa, e só se houvesse inimigo exatamente nela (10 de dano em prédio): fraco demais.
        /// </summary>
        static void Fogo(Actor d, Vector2 onde, Vector2 dir, int lado, bool chamas)
        {
            Vector2 p = onde + new Vector2(-dir.y, dir.x) * lado;
            Kingdom k = d.kingdom;
            if (k == null) return;
            float f = PintorDragao.FatorEstagio(ModClass.EstagioDe(d));
            int cx = Mathf.FloorToInt(p.x), cy = Mathf.FloorToInt(p.y);
            Area(d, k, cx, cy, RAIO_FOGO, DANO_PESSOA * f, DANO_PREDIO * f, CHANCE_INCENDIO, FOGO_NO_CHAO);
            Chamas(k, cx, cy, RAIO_FOGO, CHAMAS_POR_JATO);

            // as chamas e a fumaça do próprio jogo (visual), a cada 3 jatos, fora das nossas cidades
            if (!chamas) return;
            WorldTile t = World.world.GetTile(Mathf.FloorToInt(p.x), Mathf.FloorToInt(p.y));
            if (t == null || DaNossaCidade(t, k)) return;
            Dragon dg = null;
            try { dg = d.getActorComponent<Dragon>(); } catch { }
            if (dg != null) try { mAtaque?.Invoke(dg, new object[] { t }); } catch { }
        }

        /// <summary>O golpe principal ao passar por cima do alvo: área maior e muito mais forte.</summary>
        static void GolpeNoAlvo(Missao m)
        {
            Actor d = m.dragao;
            Kingdom k = d.kingdom;
            if (k == null) return;
            float f = PintorDragao.FatorEstagio(ModClass.EstagioDe(d));
            // o prédio-alvo leva um golpe pesado: um terço da vida dele + dano fixo
            if (m.alvoPredio != null)
            {
                try
                {
                    if (m.alvoPredio.isUsable() && EmGuerra(k, m.alvoPredio.kingdom))
                    {
                        float dano = m.alvoPredio.getMaxHealth() * 0.34f + 250f * f;
                        mGolpePredio?.Invoke(m.alvoPredio, new object[] { dano, true, AttackType.Fire, d, false, false, false });
                        if (m.alvoPredio.current_tile != null && !DaNossaCidade(m.alvoPredio.current_tile, k))
                            mFogoNoChao?.Invoke(m.alvoPredio.current_tile, new object[] { true });
                    }
                }
                catch { }
            }
            // o rei caçado leva o golpe direto
            if (m.tipo == TipoMissao.CacarRei && m.alvoAtor != null && m.alvoAtor.isAlive())
                try { mGolpe?.Invoke(m.alvoAtor, new object[] { 160f * f, true, AttackType.Fire, d, false, false, false }); } catch { }
            // explosão em volta do alvo
            int ax = Mathf.FloorToInt(m.alvo.x), ay = Mathf.FloorToInt(m.alvo.y);
            Area(d, k, ax, ay, RAIO_FOGO + 2, DANO_PESSOA * 2f * f, DANO_PREDIO * 2f * f, 0.8f, 1f); // tudo em volta pega fogo
            Chamas(k, ax, ay, RAIO_FOGO + 2, 8);
        }

        /// <summary>Esta casa é de uma cidade do mesmo reino do dragão?</summary>
        static bool DaNossaCidade(WorldTile t, Kingdom k)
        {
            City dona = null;
            try { dona = t.zone?.city; } catch { }
            return dona != null && Estrategia.ReinoDa(dona) == k; // City.kingdom é privado no jogo
        }

        static readonly List<Actor> _alvosArea = new List<Actor>();
        static readonly HashSet<Building> _prediosArea = new HashSet<Building>();

        /// <summary>
        /// Pode pôr fogo nesta casa do mapa? Só em terra de ninguém ou em cidade de reino EM GUERRA com o dragão.
        /// Nunca nas nossas cidades nem nas de reinos em paz.
        /// </summary>
        static bool PodeQueimar(WorldTile t, Kingdom k)
        {
            if (t == null) return false;
            City dona = null;
            try { dona = t.zone?.city; } catch { }
            if (dona == null) return true;
            Kingdom dono = Estrategia.ReinoDa(dona);
            return dono == null || EmGuerra(k, dono);
        }

        /// <summary>Chamas do próprio jogo que voam do jato e caem em volta, espalhando o fogo (mesmo efeito do dragão do jogo).</summary>
        static void Chamas(Kingdom k, int cx, int cy, int raio, int quantas)
        {
            for (int i = 0; i < quantas; i++)
            {
                WorldTile t = World.world.GetTile(cx + UnityEngine.Random.Range(-raio, raio + 1), cy + UnityEngine.Random.Range(-raio, raio + 1));
                if (!PodeQueimar(t, k)) continue;
                try { World.world.drop_manager.spawnParabolicDrop(t, "fire", 0f, 0.1f, 3.5f, 0.5f, 4f, UnityEngine.Random.Range(0.025f, 0.2f)); } catch { }
            }
        }

        /// <summary>
        /// Fere todos os inimigos e as construções inimigas num círculo e PÕE FOGO NA ÁREA:
        /// cada casa do mapa no círculo pega fogo com chance fogoChao (fora das nossas cidades e das de reinos em paz).
        /// </summary>
        static void Area(Actor d, Kingdom k, int cx, int cy, int raio, float danoPessoa, float danoPredio, float chanceFogo, float fogoChao)
        {
            _alvosArea.Clear();
            _prediosArea.Clear();
            for (int dx = -raio; dx <= raio; dx++)
                for (int dy = -raio; dy <= raio; dy++)
                {
                    if (dx * dx + dy * dy > raio * raio + 1) continue; // círculo
                    WorldTile t = World.world.GetTile(cx + dx, cy + dy);
                    if (t == null) continue;
                    // o chão pega fogo: é isso que faz o fogo aparecer em área
                    try { if (UnityEngine.Random.value < fogoChao && !t.isOnFire() && PodeQueimar(t, k)) mFogoNoChao?.Invoke(t, new object[] { true }); } catch { }
                    try
                    {
                        Building b = t.building;
                        if (b != null && b.isUsable() && EmGuerra(k, b.kingdom)) _prediosArea.Add(b);
                    }
                    catch { }
                    if (!t.hasUnits()) continue;
                    t.doUnits(u =>
                    {
                        if (u != null && u.isAlive() && u.kingdom != null && EmGuerra(k, u.kingdom)) _alvosArea.Add(u);
                        return true;
                    });
                }
            // o dano fica fora do doUnits: matar alguém mexe na lista de bonecos da casa
            foreach (Actor u in _alvosArea)
            {
                // PÕE FOGO na pessoa (status "pegando fogo" do jogo, o mesmo do dragão original):
                // o dano de fogo sozinho machucava mas não acendia ninguém.
                // Dentro das nossas cidades não acende (quem pega fogo espalha o incêndio pelas casas em volta).
                try
                {
                    if (UnityEngine.Random.value < CHANCE_PEGAR_FOGO && u.current_tile != null && !DaNossaCidade(u.current_tile, k))
                        ActionLibrary.addBurningEffectOnTarget(d, u, u.current_tile);
                }
                catch { }
                try { mGolpe?.Invoke(u, new object[] { danoPessoa, true, AttackType.Fire, d, false, false, false }); } catch { }
            }
            foreach (Building b in _prediosArea)
            {
                try
                {
                    WorldTile bt = b.current_tile;
                    mGolpePredio?.Invoke(b, new object[] { danoPredio, true, AttackType.Fire, d, false, false, false });
                    if (bt != null && UnityEngine.Random.value < chanceFogo && !DaNossaCidade(bt, k))
                        mFogoNoChao?.Invoke(bt, new object[] { true });
                }
                catch { }
            }
            _alvosArea.Clear();
            _prediosArea.Clear();
        }

        // partes privadas do jogo, chamadas por reflexão
        static readonly Type[] TIPOS_GOLPE = { typeof(float), typeof(bool), typeof(AttackType), typeof(BaseSimObject), typeof(bool), typeof(bool), typeof(bool) };
        static readonly System.Reflection.MethodInfo mGolpe = HarmonyLib.AccessTools.Method(typeof(Actor), "getHit", TIPOS_GOLPE);
        static readonly System.Reflection.MethodInfo mGolpePredio = HarmonyLib.AccessTools.Method(typeof(Building), "getHit", TIPOS_GOLPE);
        static readonly System.Reflection.MethodInfo mFogoNoChao = HarmonyLib.AccessTools.Method(typeof(WorldTile), "startFire", new[] { typeof(bool) });

        static readonly System.Reflection.MethodInfo mAtaque = HarmonyLib.AccessTools.Method(typeof(Dragon), "attackTile");

        /// <summary>Animação de mergulho (com fogo) durante o rasante; voo normal fora dele.</summary>
        static void Mergulho(Actor d, bool sim)
        {
            try
            {
                Dragon dg = d.getActorComponent<Dragon>();
                dg?.setFrames(sim ? DragonState.Slide : DragonState.Fly, false);
            }
            catch { }
        }

        // ---------------- avisos ----------------
        static void Avisar(Missao m)
        {
            long id = Interno.Id(m.dragao);
            if (_ultimoAviso.TryGetValue(id, out float ult) && Time.time - ult < 20f) return; // sem enxurrada de avisos
            _ultimoAviso[id] = Time.time;
            string quem = m.dragao.getName() + " (" + m.dono.getName() + ")";
            string cidade = m.cidade != null ? m.cidade.name : "";
            string txt;
            switch (m.tipo)
            {
                case TipoMissao.Interceptar: txt = quem + " voa para enfrentar o dragão " + m.alvoAtor.getName() + "!"; break;
                case TipoMissao.Defender: txt = quem + " mergulha sobre o exército que ameaça " + cidade + "!"; break;
                case TipoMissao.Batalha: txt = quem + " mergulha sobre o exército inimigo na batalha!"; break;
                case TipoMissao.CacarRei: txt = quem + " caça o rei " + m.alvoAtor.getName() + "!"; break;
                case TipoMissao.Castelo: txt = quem + " ataca o castelo de " + cidade + "!"; break;
                case TipoMissao.Porto: txt = quem + " faz rasantes sobre o porto de " + cidade + "!"; break;
                case TipoMissao.Quartel: txt = quem + " queima os quartéis de " + cidade + "!"; break;
                case TipoMissao.Terror: txt = quem + " espalha fogo sobre as casas de " + cidade + "!"; break;
                default: txt = quem + " está ferido e recua para o Fosso."; break;
            }
            ModClass.Aviso(txt);
        }
    }
}
