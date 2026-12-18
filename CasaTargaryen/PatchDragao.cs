using System;
using HarmonyLib;
using UnityEngine;

namespace CasaTargaryen
{
    /// <summary>
    /// Depois que o jogo escolhe a animação do dragão, troca os quadros pelo desenho gerado pelos genes.
    /// Mantém o mesmo número de quadros do original, para não mudar o ritmo dos ataques.
    /// </summary>
    [HarmonyPatch(typeof(Dragon), "setFrames")]
    public static class PatchDragao
    {
        static Sprite _referencia;
        public static Sprite Referencia => _referencia;
        static readonly System.Collections.Generic.HashSet<string> _aquecidos = new System.Collections.Generic.HashSet<string>();
        static bool _avisouErro;
        static int _erros; // quantos erros de desenho já aconteceram

        /// <summary>Troca de mundo: os números dos dragões se repetem, então pinta tudo de novo.</summary>
        public static void Zerar() { _aquecidos.Clear(); _aplicados.Clear(); }

        /// <summary>O que aplicamos em cada animação: para saber a quantidade e a velocidade originais do jogo.</summary>
        class Aplicado
        {
            public Sprite[] quadros;
            public int n;          // quadros originais do jogo
            public float tempo;    // tempo original entre quadros
            public bool completo;  // já está na versão final (fluida, ou de ataque)
            public DragonState estado;
            public Montaria montaria;
            public Estagio estagio;
            public long dragao;    // de qual dragão (o jogo recicla as animações entre bonecos)
            public Dragon dg;      // para redesenhar na hora, se os desenhos forem apagados
        }
        static readonly System.Collections.Generic.Dictionary<SpriteAnimation, Aplicado> _aplicados =
            new System.Collections.Generic.Dictionary<SpriteAnimation, Aplicado>();

        /// <summary>Algum quadro foi apagado da memória? (Unity: objeto destruído compara igual a null)</summary>
        static bool TemApagado(Sprite[] q)
        {
            if (q == null) return true;
            foreach (Sprite s in q) if (s == null || s.texture == null) return true;
            return false;
        }


        /// <summary>
        /// Todo quadro: se desenhos foram apagados (dragão cresceu, mudou o tamanho com -/+), redesenha NA HORA
        /// as animações que estavam usando eles. Antes a animação ficava com quadros apagados (em branco) até
        /// a próxima troca de animação: o dragão piscava ou sumia.
        /// </summary>
        public static void Renovar()
        {
            if (!PintorDragao.ApagouTudo && PintorDragao.Apagados.Count == 0) return;
            bool tudo = PintorDragao.ApagouTudo;
            var apagados = new System.Collections.Generic.HashSet<long>(PintorDragao.Apagados);
            PintorDragao.ApagouTudo = false;
            PintorDragao.Apagados.Clear();
            // pinta de novo, aos poucos, as animações completas desses dragões (senão a versão fluida não voltava após o -/+)
            if (tudo) _aquecidos.Clear();
            else _aquecidos.RemoveWhere(marca => { int i = marca.IndexOf('|'); return i > 0 && long.TryParse(marca.Substring(0, i), out long x) && apagados.Contains(x); });
            var lista = new System.Collections.Generic.List<System.Collections.Generic.KeyValuePair<SpriteAnimation, Aplicado>>(_aplicados);
            foreach (var par in lista)
            {
                if (par.Key == null || par.Value.dg == null) { _aplicados.Remove(par.Key); continue; } // componente destruído
                if (!tudo && !apagados.Contains(par.Value.dragao)) continue;
                par.Value.completo = false;
                Trocar(par.Value.dg, par.Value.estado); // como os quadros ainda são os nossos, usa a quantidade/velocidade originais
            }
        }

        /// <summary>Estados em que o jogo NÃO usa o número do quadro para atacar: dá para pôr mais quadros.</summary>
        static bool Fluido(DragonState s) => s != DragonState.LandAttack && s != DragonState.Slide;

        /// <summary>Qual animação e qual quadro dela ficam na posição i da sequência (ex.: mergulho + fogo).</summary>
        static void Parte(string[] anims, int i, out string qual, out int q)
        {
            qual = anims[0]; q = i;
            foreach (string s in anims)
            {
                int len = Animacoes.Todas[s].Length;
                if (q < len) { qual = s; return; }
                q -= len;
            }
            q = q % Animacoes.Todas[qual].Length;
        }

        // qual animação nossa usar em cada estado do dragão do jogo
        static string[] AnimacaoPara(DragonState estado)
        {
            switch (estado)
            {
                case DragonState.Fly: return new[] { "voo" };
                case DragonState.Up: return new[] { "subida" };
                case DragonState.Landing: return new[] { "pairar" };
                case DragonState.Idle: return new[] { "planar" };
                case DragonState.LandAttack: return new[] { "pairar", "fogo" };
                case DragonState.Slide: return new[] { "mergulho", "fogo" };
                case DragonState.SleepStart:
                case DragonState.SleepLoop:
                case DragonState.SleepUp: return new[] { "dormindo" };
                default: return null;
            }
        }

        static readonly System.Reflection.FieldInfo fRenderer = AccessTools.Field(typeof(SpriteAnimation), "spriteRenderer");
        static int _camadaTopo = int.MinValue;
        static bool _logouCamadas;

        /// <summary>A camada de desenho mais alta do jogo (fica por cima de árvores e prédios).</summary>
        public static int CamadaTopo()
        {
            if (_camadaTopo != int.MinValue) return _camadaTopo;
            int melhor = 0, valor = int.MinValue;
            string nomes = "";
            foreach (var c in SortingLayer.layers)
            {
                nomes += c.name + "(" + c.value + ") ";
                if (c.value > valor) { valor = c.value; melhor = c.id; }
            }
            _camadaTopo = melhor;
            ModClass.Info("Camadas: " + nomes);
            return _camadaTopo;
        }

        /// <summary>Desenha o dragão na camada mais alta do mapa (acima de árvores e prédios).</summary>
        static void PorCima(SpriteAnimation anim)
        {
            try
            {
                SpriteRenderer r = fRenderer?.GetValue(anim) as SpriteRenderer ?? anim.GetComponent<SpriteRenderer>();
                if (r == null) return;
                if (!_logouCamadas)
                {
                    _logouCamadas = true;
                    ModClass.Info("Dragão estava na camada " + r.sortingLayerName + ", vai para " + SortingLayer.IDToName(CamadaTopo()));
                }
                if (r.sortingLayerID != CamadaTopo()) r.sortingLayerID = CamadaTopo();
                if (r.sortingOrder < 30000) r.sortingOrder = 30000;
            }
            catch { }
        }

        static readonly System.Diagnostics.Stopwatch _relogio = new System.Diagnostics.Stopwatch();

        static void Postfix(Dragon __instance, DragonState pDragonState)
        {
            _relogio.Restart();
            try
            {
                Trocar(__instance, pDragonState);
            }
            finally
            {
                _relogio.Stop();
                ModClass.Medir("desenho na hora (troca de animacao)", _relogio.Elapsed.TotalMilliseconds);
            }
        }

        static void Trocar(Dragon __instance, DragonState pDragonState)
        {
            try
            {
                if (!ModClass.VisualAtivo || __instance == null) return;
                string[] anims = AnimacaoPara(pDragonState);
                if (anims == null) return;
                Actor a = Interno.AtorDoDragao(__instance);
                SpriteAnimation anim = Interno.Animacao(__instance);
                if (a == null || anim == null || anim.frames == null || anim.frames.Length == 0) return;
                Toca.RegistrarComponente(a, __instance);
                if (_referencia == null) _referencia = anim.frames[0];

                GenesDragao g = BancoGenes.Obter(a);
                Estagio e = ModClass.EstagioDe(a);
                Montaria m = ModClass.MontariaDe(a);
                // primeira vez que vemos esta fase/montaria do dragão: pinta o resto das animações aos poucos
                string marca = a.getID() + "|" + (int)e + "|" + (int)m;
                if (_aquecidos.Add(marca))
                {
                    PintorDragao.Aquecer(a.getID(), g, e, m);
                    Montaria outra = ModClass.MontariaPossivel(a); // a versão com cavaleiro também, se o dragão tem dono
                    if (outra != m) PintorDragao.Aquecer(a.getID(), g, e, outra);
                }

                // ----- quantos quadros o jogo deu e com que velocidade -----
                // Se os quadros atuais são os NOSSOS (o jogo não trocou a animação), usa o que guardamos da original.
                _aplicados.TryGetValue(anim, out Aplicado ap);
                bool jogoTrocou = ap == null || anim.frames != ap.quadros;
                int n = jogoTrocou ? anim.frames.Length : ap.n;
                float tempo = jogoTrocou ? anim.timeBetweenFrames : ap.tempo;
                if (!jogoTrocou && ap.completo && ap.estado == pDragonState && ap.montaria == m && ap.estagio == e && ap.dragao == a.getID() && !TemApagado(anim.frames)) { PorCima(anim); return; }

                // sequência completa (ex.: mergulho + fogo)
                int total = 0;
                foreach (string s in anims) total += Animacoes.Todas[s].Length;
                long id = a.getID();

                // ----- animação fluida: TODOS os quadros (com os intermediários) -----
                // Só nos estados em que o jogo não conta o número do quadro: no ataque em terra (quadros 4 e 5) e
                // no mergulho (quadro 7) o dano sai num quadro certo, então lá fica o mesmo número de quadros do jogo.
                bool fluido = Fluido(pDragonState) && total > n;
                if (fluido)
                    for (int i = 0; i < total && fluido; i++) { Parte(anims, i, out string s, out int q); fluido = PintorDragao.Pronto(id, e, s, q, m); }
                // (se ainda não está tudo pintado, usa poucos quadros agora; a fila pinta o resto e na próxima troca fica fluido)

                int quantos = fluido ? total : n;
                var novos = new Sprite[quantos];
                for (int i = 0; i < quantos; i++)
                {
                    int idx = fluido ? i : (n >= total ? i % total : i * total / n);
                    Parte(anims, idx, out string qual, out int q);
                    novos[i] = PintorDragao.CriarSprite(id, g, e, qual, q, m, _referencia, ModClass.VIRAR, ModClass.ESCALA);
                }
                PorCima(anim);

                // mesma duração do ciclo: mais quadros = cada quadro dura menos
                float novoTempo = fluido ? tempo * n / total : tempo;
                // continua do mesmo ponto da batida de asa (não volta ao começo ao trocar para a versão fluida)
                int atual = anim.currentFrameIndex, deQuantos = anim.frames.Length;
                if (deQuantos > 0 && deQuantos != quantos) anim.currentFrameIndex = Mathf.Clamp(atual * quantos / deQuantos, 0, quantos - 1);
                anim.timeBetweenFrames = novoTempo;
                anim.setFrames(novos);
                _aplicados[anim] = new Aplicado { quadros = novos, n = n, tempo = tempo, completo = fluido || !Fluido(pDragonState) || total <= n,
                                                  estado = pDragonState, montaria = m, estagio = e, dragao = id, dg = __instance };
            }
            catch (Exception ex)
            {
                // um erro só pula este desenho (o dragão fica com o visual do jogo neste quadro).
                // Antes um único erro desligava o visual novo até reabrir o jogo.
                _erros++;
                if (!_avisouErro)
                {
                    _avisouErro = true;
                    ModClass.Erro("Erro ao desenhar dragão (pulando este desenho): " + ex);
                }
                if (_erros >= 50)
                {
                    ModClass.Erro("Muitos erros ao desenhar dragões: o visual novo foi desligado.");
                    ModClass.VisualAtivo = false;
                }
            }
        }
    }
}
