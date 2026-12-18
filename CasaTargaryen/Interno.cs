using System.Collections.Generic;
using System.Reflection;
using UnityEngine;
using HarmonyLib;

namespace CasaTargaryen
{
    /// <summary>Acesso a partes internas do jogo (que não são públicas) via reflexão.</summary>
    public static class Interno
    {
        static readonly FieldInfo fActor = AccessTools.Field(typeof(BaseActorComponent), "actor");
        static readonly FieldInfo fAnim = AccessTools.Field(typeof(Dragon), "spriteAnimation");
        static readonly FieldInfo fData = AccessTools.Field(typeof(Actor), "data");
        static readonly MethodInfo mSetKingdom = AccessTools.Method(typeof(Actor), "setKingdom", new[] { typeof(Kingdom) });

        public static Actor AtorDoDragao(Dragon d) => fActor?.GetValue(d) as Actor;

        // alvos que o dragão do jogo persegue e ataca (o jogo enche isso quando alguém bate no dragão)
        static readonly FieldInfo fAggro = AccessTools.Field(typeof(Dragon), "aggroTargets");

        /// <summary>Lista de alvos do dragão (null se não deu para pegar).</summary>
        public static System.Collections.Generic.HashSet<Actor> AlvosDoDragao(Actor dragao)
        {
            try
            {
                Dragon d = dragao?.getActorComponent<Dragon>();
                return d != null ? fAggro?.GetValue(d) as System.Collections.Generic.HashSet<Actor> : null;
            }
            catch { return null; }
        }
        public static SpriteAnimation Animacao(Dragon d) => fAnim?.GetValue(d) as SpriteAnimation;

        /// <summary>Número do boneco, ou -1 se ele é null ou já foi destruído pelo jogo
        /// (num boneco destruído, getID() dá NullReferenceException).</summary>
        public static long Id(Actor a)
        {
            if (a == null) return -1;
            try { return a.getID(); } catch { return -1; }
        }

        /// <summary>Números do pai e da mãe (0 se não tem).</summary>
        public static void Pais(Actor a, out long p1, out long p2)
        {
            p1 = p2 = 0;
            try
            {
                if (fData?.GetValue(a) is ActorData d) { p1 = d.parent_id_1; p2 = d.parent_id_2; }
            }
            catch { }
        }

        public static bool EhMulher(Actor a)
        {
            if (fData == null || a == null) return false;
            ActorData data = fData.GetValue(a) as ActorData;
            return data != null && data.sex == ActorSex.Female;
        }

        static readonly MethodInfo mSetTilePos = AccessTools.Method(typeof(Actor), "setCurrentTilePosition", new[] { typeof(WorldTile) });
        static readonly MethodInfo mSetTile = AccessTools.Method(typeof(Actor), "setCurrentTile", new[] { typeof(WorldTile) });

        /// <summary>Coloca o boneco direto numa casa do mapa.</summary>
        public static void Teleportar(Actor a, WorldTile t)
        {
            if (a == null || t == null) return;
            try
            {
                PararJogo(a); // dragão preso no Fosso: o jogo não tenta levá-lo para outro lado (e virar sem parar)
                mSetTilePos?.Invoke(a, new object[] { t });
                a.current_position = new Vector2(t.posV3.x, t.posV3.y);
            }
            catch { }
        }

        static readonly MethodInfo mSetFlip = AccessTools.Method(typeof(Actor), "setFlip", new[] { typeof(bool) });
        static readonly FieldInfo fFlip = AccessTools.Field(typeof(Actor), "flip");

        /// <summary>
        /// Move o boneco para uma posição (em casas do mapa), atualizando a casa em que ele está.
        /// Também PARA o movimento do próprio jogo e vira o dragão para o lado em que o MOD está levando ele.
        /// Era isso que fazia o dragão piscar: o jogo continuava seguindo o caminho dele e decidia o lado
        /// comparando a posição (que o mod mudou) com o próximo passo dele; a cada cruzada virava o dragão
        /// de um lado para o outro, com a animação de giro, sem parar.
        /// </summary>
        public static void MoverPara(Actor a, Vector2 pos)
        {
            if (a == null) return;
            try
            {
                float dx = pos.x - a.current_position.x;
                Controlar(a);
                PararJogo(a);
                WorldTile t = World.world.GetTile(Mathf.FloorToInt(pos.x), Mathf.FloorToInt(pos.y));
                if (t != null && t != a.current_tile) mSetTile?.Invoke(a, new object[] { t });
                a.current_position = pos;
                // mesmo critério do jogo (indo para a direita = flip ligado), mas pelo movimento do mod.
                // Só vira com movimento de verdade para os lados (subindo/descendo reto não fica trocando de lado)
                if (Mathf.Abs(dx) > 0.01f) Virar(a, dx > 0f);
            }
            catch { }
        }

        /// <summary>Para o caminho que o próprio jogo estava fazendo o boneco seguir (o mod está no controle).</summary>
        public static void PararJogo(Actor a)
        {
            try { if (a != null && a.is_moving) a.stopMovement(); } catch { }
        }

        /// <summary>Vira o boneco para um lado, só se ainda não estiver virado para ele (não reinicia o giro).</summary>
        public static void Virar(Actor a, bool flip)
        {
            try
            {
                long id = Id(a);
                if (id >= 0) _lado[id] = new Lado { ator = a, flip = flip, quadro = Time.frameCount };
                if (fFlip != null && fFlip.GetValue(a) is bool atual && atual == flip) return;
                mSetFlip?.Invoke(a, new object[] { flip });
            }
            catch { }
        }

        // ---------------- lado travado enquanto o MOD controla o dragão ----------------
        // Comportamentos do próprio jogo (mergulho, sono, olhar para o alvo) também viram o dragão.
        // Com o mod voando com ele, o jogo virava para um lado e o mod para o outro, quadro sim quadro não:
        // o dragão ficava "piscando" (espelhando sem parar). Agora, enquanto o mod está no controle, vale o lado do mod.
        class Lado { public Actor ator; public bool flip; public int quadro; }
        static readonly Dictionary<long, Lado> _lado = new Dictionary<long, Lado>();
        static readonly FieldInfo fAnguloFlip = AccessTools.Field(typeof(Actor), "flip_angle");
        public static int Desvirados; // quantas viradas do jogo o mod desfez (vai para o relatório)

        /// <summary>O mod está controlando este boneco agora (moveu-o há menos de ~1/2 s)? E para qual lado?</summary>
        public static bool LadoTravado(Actor a, out bool flip)
        {
            flip = false;
            long id = Id(a);
            if (id < 0 || !_lado.TryGetValue(id, out Lado l) || l.ator != a) return false;
            if (Time.frameCount - l.quadro > 30) return false;
            flip = l.flip;
            return true;
        }

        /// <summary>Todo quadro (LateUpdate): devolve o lado do mod aos dragões que o jogo virou, sem animação de giro.</summary>
        public static void ManterLado()
        {
            if (_lado.Count == 0 || fFlip == null) return;
            List<long> velhos = null;
            foreach (var par in _lado)
            {
                Lado l = par.Value;
                if (l.ator == null || !l.ator.isAlive() || Id(l.ator) != par.Key || Time.frameCount - l.quadro > 300)
                {
                    (velhos ??= new List<long>()).Add(par.Key);
                    continue;
                }
                if (Time.frameCount - l.quadro > 30) continue; // o mod soltou o dragão: o jogo volta a decidir
                try
                {
                    if (fFlip.GetValue(l.ator) is bool atual && atual != l.flip)
                    {
                        fFlip.SetValue(l.ator, l.flip);
                        Desvirados++;
                    }
                    // sem o giro de meia volta (que, repetido, parecia piscar): já fica do lado certo
                    fAnguloFlip?.SetValue(l.ator, l.flip ? 180f : 0f);
                }
                catch { }
            }
            if (velhos != null) foreach (long id in velhos) _lado.Remove(id);
        }

        public static void ZerarLados() { _lado.Clear(); _controle.Clear(); _controlados = new HashSet<long>(); Desvirados = 0; }

        // ---------------- movimento: só o mod move o dragão que ele controla ----------------
        // O jogo continuava andando com o dragão (no Update) para onde ELE queria, e o mod empurrava para o
        // destino do mod (no LateUpdate): o dragão ia para frente e voltava um pouco, sem parar.
        static readonly Dictionary<long, int> _controle = new Dictionary<long, int>();
        // cópia só de leitura para o jogo consultar (ele move os bonecos em várias linhas ao mesmo tempo)
        static volatile HashSet<long> _controlados = new HashSet<long>();

        /// <summary>O mod está movendo este boneco neste quadro (o jogo não deve movê-lo).</summary>
        public static void Controlar(Actor a)
        {
            long id = Id(a);
            if (id >= 0) _controle[id] = Time.frameCount;
        }

        public static bool Controlado(Actor a)
        {
            var c = _controlados;
            return c.Count > 0 && c.Contains(Id(a));
        }

        /// <summary>Todo quadro (LateUpdate): atualiza quem o mod controla (soltou há mais de ~1/2 s = o jogo volta a mover).</summary>
        public static void AtualizarControle()
        {
            if (_controle.Count == 0) { if (_controlados.Count > 0) _controlados = new HashSet<long>(); return; }
            var novos = new HashSet<long>();
            List<long> velhos = null;
            foreach (var par in _controle)
            {
                if (Time.frameCount - par.Value > 30) (velhos ??= new List<long>()).Add(par.Key);
                else novos.Add(par.Key);
            }
            if (velhos != null) foreach (long id in velhos) _controle.Remove(id);
            _controlados = novos;
        }

        public static void DefinirReino(Actor a, Kingdom k)
        {
            if (a == null || k == null || a.kingdom == k) return;
            mSetKingdom?.Invoke(a, new object[] { k });
        }
    }


    /// <summary>
    /// Enquanto o mod controla o dragão, o jogo não consegue virá-lo para o outro lado
    /// (o comportamento dele de mergulho/sono/olhar para o alvo brigava com o lado do voo do mod).
    /// </summary>
    /// <summary>O jogo não anda com o dragão que o mod está movendo (acaba o vai e volta no voo).</summary>
    [HarmonyPatch(typeof(Actor), "u10_checkSmoothMovement")]
    public static class PatchSemMovimentoDoJogo
    {
        static bool Prefix(Actor __instance)
        {
            try { return !Interno.Controlado(__instance); } catch { return true; }
        }
    }

    [HarmonyPatch(typeof(Actor), "setFlip")]
    public static class PatchLadoTravado
    {
        static bool Prefix(Actor __instance, bool __0)
        {
            try { if (Interno.LadoTravado(__instance, out bool lado) && lado != __0) { Interno.Desvirados++; return false; } }
            catch { }
            return true;
        }
    }
}