using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using HarmonyLib;
using UnityEngine;

namespace CasaTargaryen
{
    /// <summary>
    /// O dragão protege o dono.
    /// - Quando um Targaryen (ou Snow) com dragão é atacado, o dragão sai do Fosso e voa até ele.
    /// - Dono adulto MONTA e o dragão ataca quem o atacou (mesmo monstro ou bandido, não só reino em guerra).
    /// - Dono criança: o dragão luta sozinho em volta dele.
    /// - O socorro dura SEGUNDOS (tempo do mundo) ou até o agressor morrer.
    /// Também guarda quem o jogador mandou montar com a tecla M (montaria à vontade).
    /// </summary>
    public static class Socorro
    {
        public static float SEGUNDOS = 30f;

        class Pedido { public Actor dono, agressor; public long idDono, idAgressor; public float ate; public bool avisou; }

        // o golpe pode acontecer fora da linha principal do jogo: os pedidos entram numa fila segura
        static readonly ConcurrentQueue<KeyValuePair<Actor, Actor>> _fila = new ConcurrentQueue<KeyValuePair<Actor, Actor>>();
        static readonly Dictionary<long, Pedido> _ativos = new Dictionary<long, Pedido>();
        // agressores que viraram alvo dos dragões (cópia só de leitura para os ganchos do jogo)
        static volatile HashSet<long> _alvos = new HashSet<long>();
        // montaria à vontade (tecla M): dono -> sim
        static readonly HashSet<long> _vontade = new HashSet<long>();

        public static void Zerar()
        {
            while (_fila.TryDequeue(out _)) { }
            _ativos.Clear(); _vontade.Clear(); _alvos = new HashSet<long>();
        }

        static bool DaCasa(Actor a) =>
            a != null && (a.hasTrait(ModClass.TRAIT_ID) || a.hasTrait(Linhagem.SEMENTE_ID));

        /// <summary>Chamado pelo gancho do golpe: guarda o pedido de socorro (rápido, sem mexer em nada).</summary>
        public static void Golpeado(Actor vitima, BaseSimObject atacante)
        {
            Actor quem = atacante as Actor;
            if (quem == null || vitima == null || quem == vitima || _fila.Count > 200) return;
            if (Protecao.EhDragao(vitima) || Protecao.EhDragao(quem)) return;
            if (!DaCasa(vitima)) return;
            if (quem.kingdom != null && quem.kingdom == vitima.kingdom) return; // briga de gente do mesmo reino: não
            _fila.Enqueue(new KeyValuePair<Actor, Actor>(vitima, quem));
        }

        public static bool Ativo(Actor dono)
        {
            long id = Interno.Id(dono);
            return id >= 0 && (_ativos.ContainsKey(id) || _vontade.Contains(id));
        }

        public static bool EmSocorro(Actor dono)
        {
            long id = Interno.Id(dono);
            return id >= 0 && _ativos.ContainsKey(id);
        }

        public static bool AVontade(Actor dono) => _vontade.Contains(Interno.Id(dono));

        public static Actor AgressorDe(Actor dono)
        {
            return _ativos.TryGetValue(Interno.Id(dono), out Pedido p) ? p.agressor : null;
        }

        /// <summary>Este boneco atacou alguém da família e virou alvo dos dragões?</summary>
        public static bool EhAlvo(Actor a)
        {
            var s = _alvos;
            return s.Count > 0 && a != null && s.Contains(Interno.Id(a));
        }

        /// <summary>Tecla M: monta (ou desmonta) à vontade. true = agora está à vontade.</summary>
        public static bool AlternarVontade(Actor dono)
        {
            long id = Interno.Id(dono);
            if (id < 0) return false;
            if (_vontade.Remove(id)) return false;
            _vontade.Add(id);
            return true;
        }

        /// <summary>Linha principal, ~2 vezes por segundo: atende os pedidos e encerra os que acabaram.</summary>
        public static void Atualizar()
        {
            int n = 0;
            while (n++ < 50 && _fila.TryDequeue(out var par))
            {
                Actor dono = par.Key, agr = par.Value;
                if (dono == null || agr == null || !dono.isAlive() || !agr.isAlive()) continue;
                if (!ModClass.TemDragao(dono, out Actor d) || ModClass.EstagioDe(d) < Estagio.Jovem) continue; // filhote não socorre
                long id = Interno.Id(dono);
                if (id < 0) continue;
                if (!_ativos.TryGetValue(id, out Pedido p)) _ativos[id] = p = new Pedido();
                p.dono = dono; p.idDono = id;
                p.agressor = agr; p.idAgressor = Interno.Id(agr);
                p.ate = Tempo.Agora + SEGUNDOS;
            }

            var alvos = new HashSet<long>();
            List<long> acabou = null;
            foreach (var par in _ativos)
            {
                Pedido p = par.Value;
                bool vivo = p.dono != null && p.dono.isAlive() && Interno.Id(p.dono) == p.idDono;
                bool agressorVivo = p.agressor != null && p.agressor.isAlive() && Interno.Id(p.agressor) == p.idAgressor;
                if (!vivo || !agressorVivo || Tempo.Agora > p.ate || !ModClass.TemDragao(p.dono, out Actor d))
                {
                    (acabou ??= new List<long>()).Add(par.Key);
                    continue;
                }
                alvos.Add(p.idAgressor);
                if (!p.avisou)
                {
                    p.avisou = true;
                    ModClass.Aviso(d.getName() + " voa em socorro de " + p.dono.getName() + "!");
                }
                // dono adulto: a Cavalgada faz ele montar (a cada 2 s). Criança: o dragão luta sozinho em volta dela.
                if (!p.dono.isAdult()) Defender(d, p.dono, p.agressor);
            }
            if (acabou != null) foreach (long id in acabou) _ativos.Remove(id);
            foreach (long id in new List<long>(_vontade))
            {
                Actor x = null;
                try { x = World.world.units.get(id); } catch { }
                if (x == null || !x.isAlive() || !ModClass.TemDragao(x, out _)) _vontade.Remove(id);
            }
            _alvos = alvos;
        }

        /// <summary>O dragão (sem cavaleiro) vai até o agressor e ataca, com o dragão do próprio jogo.</summary>
        public static void Defender(Actor d, Actor dono, Actor agressor)
        {
            if (d == null || agressor == null || agressor.current_tile == null || d.current_tile == null) return;
            Toca.Soltar(d);
            int dx = agressor.current_tile.x - d.current_tile.x, dy = agressor.current_tile.y - d.current_tile.y;
            if (dx * dx + dy * dy > 6 * 6)
            {
                if (!Toca.EstaVoando(d)) Toca.Voar(d, agressor.current_tile);
                return;
            }
            Toca.Parar(d);
            var alvos = Interno.AlvosDoDragao(d);
            if (alvos == null || alvos.Contains(agressor)) return;
            alvos.Add(agressor);
            try { d.cancelAllBeh(); d.setTask("dragon_fly", true, false, false); } catch { }
        }
    }

    /// <summary>Quem acerta alguém da família vira pedido de socorro para o dragão dele.</summary>
    [HarmonyPatch(typeof(Actor), "getHit")]
    public static class PatchSocorro
    {
        static void Postfix(Actor __instance, BaseSimObject pAttacker)
        {
            try { Socorro.Golpeado(__instance, pAttacker); } catch { }
        }
    }
}
