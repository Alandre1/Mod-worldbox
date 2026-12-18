using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using HarmonyLib;
using UnityEngine;

namespace CasaTargaryen
{
    /// <summary>
    /// Quando o cavaleiro monta no dragão:
    /// - em paz e perto de casa: anda a pé normalmente; o dragão fica perto da cidade, sem cavaleiro;
    /// - em guerra, ou viajando para longe: monta. O boneco some do chão e é levado pelo dragão.
    /// </summary>
    public static class Cavalgada
    {
        public static int DISTANCIA_VIAGEM = 40;   // casas até o destino para valer a pena voar
        public static int RAIO_CASA = 15;          // em paz, o dragão fica até essa distância da cidade

        static readonly HashSet<long> _montados = new HashSet<long>();          // ids dos cavaleiros montados
        static readonly Dictionary<long, WorldTile> _destinoViagem = new Dictionary<long, WorldTile>();

        static readonly FieldInfo fAlvo = AccessTools.Field(typeof(Actor), "tile_target");
        static readonly MethodInfo mSetTile = AccessTools.Method(typeof(Actor), "setCurrentTilePosition", new[] { typeof(WorldTile) });

        public static bool EstaMontado(Actor a) => a != null && _montados.Count > 0 && _montados.Contains(Interno.Id(a)); // Id: não trava com boneco destruído
        public static int Montados => _montados.Count;

        static int Dist2(WorldTile a, WorldTile b)
        {
            if (a == null || b == null) return int.MaxValue;
            int dx = a.x - b.x, dy = a.y - b.y;
            return dx * dx + dy * dy;
        }

        static bool EmGuerra(Kingdom k)
        {
            try { return k != null && k.getWars(false).Any(); } catch { return false; }
        }

        static WorldTile Casa(Actor a)
        {
            try { if (a.city != null) return a.city.getTile(false); } catch { }
            return null;
        }

        static readonly HashSet<long> _chamados = new HashSet<long>(); // donos que chamaram o dragão neste ciclo

        /// <summary>O dono está chamando o dragão (guerra ou viagem): o fosso não deve recolhê-lo.</summary>
        public static bool FoiChamado(Actor dono) => dono != null && _chamados.Contains(Interno.Id(dono));

        /// <summary>Chamado a cada 2 segundos para cada cavaleiro com dragão.</summary>
        public static void Decidir(Actor dono, Actor dragao, Kingdom k)
        {
            long id = dono.getID();
            bool montado = _montados.Contains(id);
            bool guerra = EmGuerra(k);
            // atacado (socorro) ou mandado montar pela tecla M: monta mesmo em paz
            bool socorro = Socorro.Ativo(dono);
            _chamados.Remove(id);

            if (!montado)
            {
                WorldTile alvo = null;
                try { alvo = fAlvo?.GetValue(dono) as WorldTile; } catch { }
                bool viagemLonga = alvo != null && Dist2(dono.current_tile, alvo) > DISTANCIA_VIAGEM * DISTANCIA_VIAGEM;
                bool podeMontar = dono.isAdult() && ModClass.EstagioDe(dragao) >= Estagio.Jovem; // filhote não aguenta cavaleiro
                if ((guerra || viagemLonga || socorro) && podeMontar && dono.current_tile != null)
                {
                    // o dragão sai do fosso e vem até o dono
                    _chamados.Add(id);
                    Toca.Soltar(dragao);
                    if (Dist2(dono.current_tile, dragao.current_tile) > 3 * 3)
                    {
                        if (!Toca.EstaVoando(dragao)) Toca.Voar(dragao, dono.current_tile);
                        return;
                    }
                    Toca.Parar(dragao);
                    _montados.Add(id);
                    _chamados.Remove(id);
                    if (viagemLonga) { _destinoViagem[id] = alvo; Toca.Voar(dragao, alvo); }
                    else _destinoViagem.Remove(id);
                    // na guerra o aviso aparece na tela (antes ia só para o log e parecia que os dragões não lutavam)
                    if (Socorro.EmSocorro(dono)) ModClass.Aviso(dono.getName() + " montou em " + dragao.getName() + " para se defender!");
                    else if (Socorro.AVontade(dono)) ModClass.Aviso(dono.getName() + " montou em " + dragao.getName() + "!");
                    else if (guerra) ModClass.Aviso(dono.getName() + " montou em " + dragao.getName() + " e voa para a guerra!");
                    else ModClass.Info(dono.getName() + " montou em " + dragao.getName() + " para viajar.");
                }
                // em paz o dragão fica guardado no Fosso dos Dragões (Toca.Recolher)
                return;
            }

            // montado
            Toca.Soltar(dragao);
            _destinoViagem.TryGetValue(id, out WorldTile destino);
            bool chegou = destino != null && Dist2(dragao.current_tile, destino) <= 3 * 3;
            if (destino != null && !chegou && !Toca.EstaVoando(dragao)) Toca.Voar(dragao, destino);
            if ((!guerra && !socorro && destino == null) || chegou)
            {
                GuerraDragao.Cancelar(dragao);
                Toca.Parar(dragao);
                Desmontar(dono, dragao);
                return;
            }
            // atacado: o dragão vai atrás de quem atacou o dono (antes de qualquer missão de guerra)
            Actor agressor = Socorro.AgressorDe(dono);
            if (agressor != null && destino == null)
            {
                GuerraDragao.Cancelar(dragao);
                Socorro.Defender(dragao, dono, agressor);
                try { dono.cancelAllBeh(); } catch { }
                return;
            }
            // montado à vontade (tecla M), sem guerra: fica no ar com o cavaleiro até apertar M de novo
            if (!guerra && destino == null && Socorro.AVontade(dono)) { try { dono.cancelAllBeh(); } catch { } return; }
            // na guerra: primeiro a inteligência escolhe um alvo (dragão inimigo, rei, castelo, porto, quartel,
            // exército perto das nossas cidades...) e ataca em rasantes. Só sem alvo bom ela cai no jeito antigo.
            if (guerra && destino == null && GuerraDragao.Comandar(dono, dragao, k))
            {
                try { dono.cancelAllBeh(); } catch { }
                return;
            }
            // sem missão: voa para onde a estratégia do reino manda (defender ou atacar); lá, o dragão luta sozinho
            if (guerra && destino == null && !Toca.EstaVoando(dragao))
            {
                int cavaleiros = _montados.Count(m => { Actor x = null; try { x = World.world.units.get(m); } catch { } return x != null && x.kingdom == k; });
                WorldTile ir = Estrategia.DestinoDoDragao(dono, k, cavaleiros);
                if (ir != null && Dist2(dragao.current_tile, ir) > 12 * 12) Toca.Voar(dragao, ir);
                else Lutar(dragao, k); // chegou (ou não há destino): ataca os inimigos por perto
            }
            try { dono.cancelAllBeh(); } catch { }
        }

        public static int RAIO_COMBATE = 18;   // casas: inimigos até essa distância viram alvo do dragão

        /// <summary>
        /// O mod só levava o dragão voando até o alvo e o deixava parado no ar: ele não atacava, não pousava
        /// e por isso também quase não levava dano. Agora os inimigos por perto viram alvos do próprio dragão
        /// do jogo, que mergulha, cospe fogo e pousa para atacar (e fica vulnerável, como deve ser).
        /// </summary>
        static void Lutar(Actor dragao, Kingdom k)
        {
            var alvos = Interno.AlvosDoDragao(dragao);
            WorldTile aqui = dragao.current_tile;
            if (alvos == null || aqui == null) return;
            alvos.RemoveWhere(a => a == null || !a.isAlive());
            bool estavaSemAlvo = alvos.Count == 0;

            // os inimigos mais próximos (no máximo 6), de todos os reinos em guerra com este
            var perto = new List<KeyValuePair<int, Actor>>();
            foreach (Kingdom o in World.world.kingdoms.list)
            {
                if (o == null || o == k || !o.isAlive()) continue;
                bool inimigo;
                try { inimigo = k.isInWarWith(o); } catch { inimigo = false; }
                if (!inimigo) continue;
                foreach (Actor u in o.getUnits())
                {
                    if (u == null || !u.isAlive() || u.current_tile == null) continue;
                    int d2 = Dist2(aqui, u.current_tile);
                    if (d2 <= RAIO_COMBATE * RAIO_COMBATE) perto.Add(new KeyValuePair<int, Actor>(d2, u));
                }
            }
            if (perto.Count == 0) return;
            foreach (var p in perto.OrderBy(x => x.Key).Take(6)) alvos.Add(p.Value);

            // dragão estava à toa: manda o jogo fazê-lo voar atrás dos alvos (mesmo comando de quando apanha)
            if (estavaSemAlvo)
            {
                try { dragao.cancelAllBeh(); dragao.setTask("dragon_fly", true, false, false); } catch { }
            }
        }

        public static void Desmontar(Actor dono, Actor dragao)
        {
            if (dono == null) return;
            if (!_montados.Remove(dono.getID())) return;
            _destinoViagem.Remove(dono.getID());
            GuerraDragao.Cancelar(dragao); // desmontou: acaba a missão de guerra
            if (dragao != null)
            {
                Levar(dono, dragao);
            }
        }

        /// <summary>Todo quadro: o cavaleiro montado vai junto com o dragão.</summary>
        public static void Carregar(Dictionary<long, Actor> dragoes)
        {
            if (_montados.Count == 0) return;
            var soltar = new List<long>();
            foreach (long id in _montados)
            {
                if (!dragoes.TryGetValue(id, out Actor dragao) || dragao == null || !dragao.isAlive())
                {
                    soltar.Add(id);
                    continue;
                }
                Actor dono = null;
                try { dono = World.world.units.get(id); } catch { }
                if (dono == null || !dono.isAlive()) { soltar.Add(id); continue; }
                Levar(dono, dragao);
            }
            foreach (long id in soltar) { _montados.Remove(id); _destinoViagem.Remove(id); }
        }

        static void Levar(Actor dono, Actor dragao)
        {
            try
            {
                if (dragao.current_tile != null && dono.current_tile != dragao.current_tile)
                    mSetTile?.Invoke(dono, new object[] { dragao.current_tile });
                dono.current_position = dragao.current_position;
            }
            catch { }
        }

        /// <summary>Troca de mundo: ninguém está montado.</summary>
        public static void Zerar() { _montados.Clear(); _destinoViagem.Clear(); _chamados.Clear(); }

        public static void Esquecer(long donoId)
        {
            _chamados.Remove(donoId);
            _montados.Remove(donoId);
            _destinoViagem.Remove(donoId);
        }
    }

    /// <summary>Esconde do chão o boneco de quem está montado (zera a escala dele na renderização).</summary>
    [HarmonyPatch]
    public static class PatchEsconderMontados
    {
        static IEnumerable<MethodBase> TargetMethods()
        {
            var a = AccessTools.Method(typeof(ActorManager), "precalculateRenderDataNormal");
            var b = AccessTools.Method(typeof(ActorManager), "precalculateRenderDataParallel");
            if (a != null) yield return a;
            if (b != null) yield return b;
        }

        static bool _avisou;

        static void Postfix(ActorManager __instance)
        {
            long t0 = Medidor.Inicio();
            try
            {
                bool esconderGuardados = Toca.ESCONDER && Toca.Guardados > 0; // dragão no fosso só some se a config mandar
                if (Cavalgada.Montados == 0 && !esconderGuardados) return; // nada para esconder
                var vis = __instance.visible_units;
                var rd = __instance.render_data;
                if (vis == null || rd == null || vis.array == null || rd.scales == null) return;
                int n = Math.Min(vis.count, rd.scales.Length);
                for (int i = 0; i < n; i++)
                {
                    Actor a = vis.array[i];
                    if (a == null || !(Cavalgada.EstaMontado(a) || (esconderGuardados && Toca.EstaGuardado(a)))) continue;
                    rd.scales[i] = Vector3.zero;
                    if (rd.shadows != null && i < rd.shadows.Length) rd.shadows[i] = false;
                    if (rd.has_item != null && i < rd.has_item.Length) rd.has_item[i] = false;
                }
            }
            catch (Exception e)
            {
                if (_avisou) return;
                _avisou = true;
                ModClass.Erro("Não consegui esconder cavaleiros montados: " + e.Message);
            }
            finally { Medidor.Fim(Medidor.ESCONDER, t0); }
        }
    }
}
