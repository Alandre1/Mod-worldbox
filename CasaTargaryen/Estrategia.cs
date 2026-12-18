using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using HarmonyLib;
using UnityEngine;

namespace CasaTargaryen
{
    public enum Postura { AtaqueTotal, AtaqueCauteloso, Defesa }

    public class Plano
    {
        public Postura postura;
        public City alvo;                                   // cidade inimiga onde todas as cidades concentram o ataque
        public readonly HashSet<City> ameacadas = new HashSet<City>(); // nossas cidades com inimigo perto: o exército fica para defender
        public City maisAmeacada;
        public float forca, forcaInimiga;
        public float emDefesaDesde = -1f;
    }

    /// <summary>
    /// Inteligência de guerra para TODOS os reis do mundo:
    /// - compara a força dos dois lados e escolhe uma postura (ataque total, ataque cauteloso ou defesa);
    /// - concentra o ataque de todas as cidades numa só cidade inimiga (a mais fraca e próxima; a capital quando está forte);
    /// - segura o exército em casa quando a cidade está sendo ameaçada;
    /// - pede paz quando está perdendo feio há muito tempo;
    /// - guerreiros muito feridos recuam para a cidade.
    /// Para os Targaryen: o rei defende o reino com o dragão, os príncipes atacam o alvo.
    /// </summary>
    public static class Estrategia
    {
        public static bool ATIVA = true;
        public static string AVISOS = "targaryen";   // "todos", "targaryen" ou "nenhum"
        const float INTERVALO = 5f;
        const int RAIO_AMEACA = 25;

        static readonly Dictionary<long, Plano> _planos = new Dictionary<long, Plano>();
        // quantos guerreiros/dragões de cada reino há em cada região 8x8 do mapa (contar perto fica muito mais rápido)
        const int CELULA = 8;
        static readonly Dictionary<long, Dictionary<int, int>> _guerreiros = new Dictionary<long, Dictionary<int, int>>();
        static readonly Dictionary<long, Dictionary<int, int>> _dragoes = new Dictionary<long, Dictionary<int, int>>();
        static readonly Dictionary<long, int> _totalDragoes = new Dictionary<long, int>();

        static int Celula(int cx, int cy) => (cx << 16) ^ (cy & 0xFFFF);

        static void Somar(Dictionary<long, Dictionary<int, int>> mapa, long reino, WorldTile t)
        {
            if (!mapa.TryGetValue(reino, out var grade)) mapa[reino] = grade = new Dictionary<int, int>();
            int c = Celula(t.x / CELULA, t.y / CELULA);
            grade.TryGetValue(c, out int n);
            grade[c] = n + 1;
        }
        static float _timer = 99f;
        static readonly Dictionary<long, float> _recuou = new Dictionary<long, float>();
        static bool _avisouErro;

        static readonly FieldInfo fReino = AccessTools.Field(typeof(City), "kingdom");
        public static Kingdom ReinoDa(City c)
        {
            try { return c == null ? null : fReino?.GetValue(c) as Kingdom; } catch { return null; }
        }

        public static Plano PlanoDe(Kingdom k)
        {
            if (k == null) return null;
            return _planos.TryGetValue(k.getID(), out Plano p) ? p : null;
        }

        static int Dist2(WorldTile a, WorldTile b)
        {
            if (a == null || b == null) return int.MaxValue;
            int dx = a.x - b.x, dy = a.y - b.y;
            return dx * dx + dy * dy;
        }

        static int ContarPerto(Dictionary<int, int> grade, WorldTile t, int raio)
        {
            if (grade == null || grade.Count == 0 || t == null) return 0;
            int n = 0;
            int c0x = (t.x - raio) / CELULA, c1x = (t.x + raio) / CELULA;
            int c0y = (t.y - raio) / CELULA, c1y = (t.y + raio) / CELULA;
            float lim = (raio + CELULA * 0.71f) * (raio + CELULA * 0.71f);
            for (int cx = c0x; cx <= c1x; cx++)
                for (int cy = c0y; cy <= c1y; cy++)
                {
                    float mx = cx * CELULA + CELULA * 0.5f - t.x, my = cy * CELULA + CELULA * 0.5f - t.y;
                    if (mx * mx + my * my > lim) continue;
                    if (grade.TryGetValue(Celula(cx, cy), out int k)) n += k;
                }
            return n;
        }

        /// <summary>Quantos guerreiros e dragões de reinos em guerra com k estão perto de t (dados de até 5 s atrás).</summary>
        public static void InimigosPerto(Kingdom k, WorldTile t, int raio, out int guerreiros, out int dragoes)
        {
            guerreiros = 0; dragoes = 0;
            if (k == null || t == null) return;
            foreach (Kingdom o in World.world.kingdoms.list)
            {
                if (o == null || o == k || !o.isAlive()) continue;
                bool inimigo;
                try { inimigo = k.isInWarWith(o); } catch { inimigo = false; }
                if (!inimigo) continue;
                _guerreiros.TryGetValue(o.getID(), out var g);
                _dragoes.TryGetValue(o.getID(), out var d);
                guerreiros += ContarPerto(g, t, raio);
                dragoes += ContarPerto(d, t, raio);
            }
        }

        /// <summary>Troca de mundo: esquece planos e contagens (guardam cidades e números do mundo velho).</summary>
        public static void Zerar()
        {
            _planos.Clear(); _guerreiros.Clear(); _dragoes.Clear(); _totalDragoes.Clear(); _recuou.Clear();
            _timer = 99f;
        }

        static void Avisar(Kingdom k, string msg)
        {
            if (AVISOS == "nenhum") { ModClass.Info(msg); return; }
            if (AVISOS == "todos" || Danca.EhCasaTargaryen(k)) ModClass.Aviso(msg);
            else ModClass.Info(msg);
        }

        public static void Atualizar(float dt)
        {
            _timer += dt;
            if (_timer < INTERVALO) return;
            _timer = 0f;
            if (!ATIVA) { _planos.Clear(); return; }
            try { Calcular(); }
            catch (Exception e)
            {
                if (_avisouErro) return;
                _avisouErro = true;
                ModClass.Erro("Erro na estratégia de guerra: " + e);
            }
        }

        static void Calcular()
        {
            // 1) onde estão os guerreiros e dragões de cada reino
            _guerreiros.Clear(); _dragoes.Clear(); _totalDragoes.Clear();
            var feridos = new List<Actor>();
            List<Actor> todos = World.world.units.getSimpleList();
            for (int i = 0; i < todos.Count; i++)
            {
                Actor a = todos[i];
                if (a == null || !a.isAlive() || a.kingdom == null || a.current_tile == null) continue;
                long kid = a.kingdom.getID();
                if (a.asset != null && a.asset.id == "dragon")
                {
                    Somar(_dragoes, kid, a.current_tile);
                    _totalDragoes.TryGetValue(kid, out int nd);
                    _totalDragoes[kid] = nd + 1;
                    continue;
                }
                if (!a.isWarrior()) continue;
                Somar(_guerreiros, kid, a.current_tile);
                if (a.getHealthRatio() < 0.3f) feridos.Add(a);
            }

            // 2) um plano para cada reino em guerra
            var reinos = new List<Kingdom>();
            foreach (Kingdom k in World.world.kingdoms.list) if (k != null && k.isAlive() && k.isCiv()) reinos.Add(k);
            var vivos = new HashSet<long>();
            foreach (Kingdom k in reinos)
            {
                var inimigos = new List<Kingdom>();
                foreach (Kingdom o in reinos)
                {
                    if (o == k) continue;
                    bool guerra;
                    try { guerra = k.isInWarWith(o); } catch { guerra = false; }
                    if (guerra) inimigos.Add(o);
                }
                if (inimigos.Count == 0) continue;
                vivos.Add(k.getID());
                if (!_planos.TryGetValue(k.getID(), out Plano p)) _planos[k.getID()] = p = new Plano { postura = (Postura)(-1) };
                Planejar(k, inimigos, p);
            }
            foreach (long id in _planos.Keys.ToList()) if (!vivos.Contains(id)) _planos.Remove(id);
            Rivais.Verificar(reinos); // reinos rivais declaram guerra aos Targaryen

            // 3) guerreiros muito feridos recuam para a cidade deles
            //    (cada um recebe a ordem no máximo a cada 20 s, e no máximo 15 ordens por vez: calcular caminho pesa)
            int ordens = 0;
            float agora = Tempo.Agora; // tempo do mundo
            foreach (Actor a in feridos)
            {
                if (ordens >= 15) break;
                if (a.city == null || PlanoDe(a.kingdom) == null) continue;
                if (_recuou.TryGetValue(a.getID(), out float quando) && agora - quando < 20f) continue;
                WorldTile casa = a.city.getTile(false);
                if (casa == null || Dist2(casa, a.current_tile) <= 6 * 6) continue;
                try { a.cancelAllBeh(); a.moveTo(casa); } catch { }
                _recuou[a.getID()] = agora;
                ordens++;
            }
            if (_recuou.Count > 500) _recuou.Clear();
        }

        // quanto vale um dragão. Antes: 12 guerreiros na força e 8 defensores por cidade. Com isso todo reino
        // contra os Targaryen se achava fraco, ficava na defesa (só atacava cidade vazia) e pedia paz: ninguém os atacava.
        public static float PESO_DRAGAO_FORCA = 5f;
        public static float PESO_DRAGAO_DEFESA = 3f;

        public static float Forca(Kingdom k)
        {
            _totalDragoes.TryGetValue(k.getID(), out int d);
            return k.countTotalWarriors() + k.getPopulationPeople() * 0.1f + d * PESO_DRAGAO_FORCA;
        }

        static void Planejar(Kingdom k, List<Kingdom> inimigos, Plano p)
        {
            p.forca = Forca(k);
            // a casa Targaryen confia nos PRÓPRIOS dragões (cada um vale 12 guerreiros para ela, 5 para os inimigos).
            // Antes ela se achava fraca com vários dragões vivos, ficava na defesa e pedia paz.
            bool casa = Danca.EhCasaTargaryen(k);
            if (casa) { _totalDragoes.TryGetValue(k.getID(), out int meus); p.forca += meus * (12f - PESO_DRAGAO_FORCA); }
            p.forcaInimiga = 0f;
            foreach (Kingdom o in inimigos) p.forcaInimiga += Forca(o);
            float razao = p.forca / Mathf.Max(1f, p.forcaInimiga);
            Postura nova = razao >= 1.2f ? Postura.AtaqueTotal : (razao >= 0.7f ? Postura.AtaqueCauteloso : Postura.Defesa);
            // contra os Targaryen os reinos ENFRENTAM os dragões: só se escondem se estiverem perdendo feio
            bool contraTargaryen = !Danca.EhCasaTargaryen(k) && inimigos.Any(Danca.EhCasaTargaryen);
            if (contraTargaryen && nova == Postura.Defesa && razao >= 0.35f) nova = Postura.AtaqueCauteloso;

            // cidades ameaçadas: muitos inimigos por perto em comparação com os defensores
            p.ameacadas.Clear();
            p.maisAmeacada = null;
            int pior = 0;
            foreach (City c in k.cities)
            {
                WorldTile ct = c?.getTile(false);
                if (ct == null) continue;
                InimigosPerto(k, ct, RAIO_AMEACA, out int g, out int d);
                int perigo = g + d * 8;
                if (perigo >= 3 && perigo > c.countWarriors() * 0.6f)
                {
                    p.ameacadas.Add(c);
                    if (perigo > pior) { pior = perigo; p.maisAmeacada = c; }
                }
            }

            // alvo: a cidade inimiga mais fácil de tomar (poucos defensores, perto); capital se estamos muito fortes
            City melhor = null;
            float melhorNota = float.MaxValue;
            foreach (Kingdom o in inimigos)
                foreach (City ec in o.cities)
                {
                    WorldTile et = ec?.getTile(false);
                    if (et == null) continue;
                    int dist2 = int.MaxValue;
                    foreach (City c in k.cities)
                    {
                        WorldTile ct = c?.getTile(false);
                        if (ct == null || !ct.isSameIsland(et)) continue;
                        dist2 = Math.Min(dist2, Dist2(ct, et));
                    }
                    if (dist2 == int.MaxValue) continue; // não dá para chegar a pé
                    _guerreiros.TryGetValue(o.getID(), out var go);
                    _dragoes.TryGetValue(o.getID(), out var dgo);
                    int defensores = ec.countWarriors() + ContarPerto(go, et, 15) + Mathf.RoundToInt(ContarPerto(dgo, et, 15) * PESO_DRAGAO_DEFESA);
                    float nota = defensores * 4f + Mathf.Sqrt(dist2) * 0.25f;
                    if (contraTargaryen && Danca.EhCasaTargaryen(o)) nota -= 25f; // os Targaryen são o inimigo principal
                    if (ec == o.capital) nota += nova == Postura.AtaqueTotal ? -30f : 20f;
                    if (nova == Postura.Defesa && defensores > 2) continue; // na defesa, só contra-ataca cidade quase vazia
                    if (nota < melhorNota) { melhorNota = nota; melhor = ec; }
                }

            bool mudouPostura = p.postura != nova, mudouAlvo = p.alvo != melhor;
            p.postura = nova;
            p.alvo = melhor;
            if (mudouPostura || (mudouAlvo && melhor != null))
            {
                string txt = nova == Postura.AtaqueTotal ? "ataque total" : nova == Postura.AtaqueCauteloso ? "ataque cauteloso" : "defesa";
                Avisar(k, k.name + ": " + txt + (melhor != null ? ", exércitos concentrados em " + melhor.name : ", exércitos guardando as cidades"));
            }

            // pede paz quando está perdendo feio há mais de 2 minutos
            if (nova == Postura.Defesa)
            {
                if (p.emDefesaDesde < 0f) p.emDefesaDesde = Tempo.Agora;
                // contra os Targaryen aguentam mais antes de pedir paz (antes desistiam em 2 minutos)
                float limite = contraTargaryen ? 0.25f : 0.35f, espera = contraTargaryen ? 240f : 120f;
                // com dragão capaz de lutar, a casa Targaryen nunca se rende
                bool temDragao = casa && ModClass.DragoesDe(k).Any(d => d != null && d.isAlive() && ModClass.EstagioDe(d) >= Estagio.Jovem);
                if (!temDragao && razao < limite && Tempo.Agora - p.emDefesaDesde > espera) PedirPaz(k, p);
            }
            else p.emDefesaDesde = -1f;
        }

        static void PedirPaz(Kingdom k, Plano p)
        {
            try
            {
                var guerras = k.getWars(false).ToList();
                if (guerras.Count == 0) return;
                foreach (War w in guerras) World.world.wars.endWar(w, WarWinner.Peace);
                p.emDefesaDesde = -1f;
                Avisar(k, k.name + " está perdendo a guerra e pediu a paz.");
            }
            catch (Exception e) { ModClass.Erro("Não consegui fazer a paz: " + e.Message); }
        }

        /// <summary>Para onde o cavaleiro de dragão deve voar na guerra.
        /// O rei defende a cidade mais ameaçada (ou guarda a capital se há outros cavaleiros); os outros atacam o alvo.</summary>
        public static WorldTile DestinoDoDragao(Actor dono, Kingdom k, int cavaleirosDoReino)
        {
            Plano p = PlanoDe(k);
            if (p == null) return null;
            City defender = p.maisAmeacada, atacar = p.alvo;
            City escolha;
            if (k.king == dono)
                escolha = defender ?? (cavaleirosDoReino >= 2 ? k.capital : atacar);
            else
                escolha = atacar ?? defender;
            return escolha?.getTile(false);
        }
    }

    /// <summary>Todas as cidades do reino atacam o alvo escolhido pelo plano (força concentrada).</summary>
    [HarmonyPatch]
    public static class PatchAlvoDeAtaque
    {
        static MethodBase _alvo;

        static bool Prepare()
        {
            Type t = AccessTools.TypeByName("ai.behaviours.CityBehCheckAttackZone");
            _alvo = t != null ? AccessTools.Method(t, "findTargetCity") : null;
            if (_alvo == null) ModClass.Erro("Estratégia: não achei findTargetCity, alvo de ataque fica com o jogo.");
            return _alvo != null;
        }

        static MethodBase TargetMethod() => _alvo;

        static void Postfix(City pOurCity, ref City __result)
        {
            long t0 = Medidor.Inicio();
            try { Escolher(pOurCity, ref __result); }
            finally { Medidor.Fim(Medidor.ALVO, t0); }
        }

        static void Escolher(City pOurCity, ref City __result)
        {
            try
            {
                if (!Estrategia.ATIVA || pOurCity == null) return;
                Plano p = Estrategia.PlanoDe(Estrategia.ReinoDa(pOurCity));
                if (p == null) return;
                if (p.postura == Postura.Defesa) { __result = p.alvo; return; } // só contra-ataque fácil, ou ninguém sai
                if (__result == null || p.alvo == null) return;
                WorldTile nossa = pOurCity.getTile(false), deles = p.alvo.getTile(false);
                if (nossa != null && deles != null && nossa.isSameIsland(deles)) __result = p.alvo;
            }
            catch { }
        }
    }

    /// <summary>Cidade ameaçada não manda o exército embora: ele fica para defender.</summary>
    [HarmonyPatch(typeof(City), nameof(City.isOkToSendArmy))]
    public static class PatchSegurarExercito
    {
        static void Postfix(City __instance, ref bool __result)
        {
            long t0 = Medidor.Inicio();
            try
            {
                if (!__result || !Estrategia.ATIVA) return;
                Plano p = Estrategia.PlanoDe(Estrategia.ReinoDa(__instance));
                if (p != null && p.ameacadas.Contains(__instance)) __result = false;
            }
            catch { }
            finally { Medidor.Fim(Medidor.EXERCITO, t0); }
        }
    }
}
