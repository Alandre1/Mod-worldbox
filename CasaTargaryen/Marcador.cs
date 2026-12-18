using UnityEngine;

namespace CasaTargaryen
{
    /// <summary>
    /// Seta vermelha que fica pulando em cima do montador quando você abre o dragão dele com a lupa.
    /// Segue o montador pelo mapa (se ele está montado, a seta fica em cima do dragão).
    /// Some sozinha quando o dragão deixa de estar aberto (depois de alguns segundos) ou o montador morre.
    /// </summary>
    public static class Marcador
    {
        static GameObject _seta;
        static SpriteRenderer _render;
        static Actor _alvo;
        static float _ate;          // até quando a seta fica na tela (Time.unscaledTime)
        static Sprite _sprite;

        /// <summary>Mostra a seta em cima de alguém por alguns segundos (null esconde).</summary>
        public static void Mostrar(Actor alvo, float segundos = 6f)
        {
            if (alvo == null || !alvo.isAlive()) { Esconder(); return; }
            _alvo = alvo;
            _ate = Time.unscaledTime + segundos;
            Criar();
            _seta.SetActive(true);
        }

        /// <summary>Enquanto o dragão continua aberto, a seta não some.</summary>
        public static void Manter(Actor alvo, float segundos = 6f)
        {
            if (alvo == null || alvo != _alvo) return;
            _ate = Mathf.Max(_ate, Time.unscaledTime + segundos);
        }

        public static void Esconder()
        {
            _alvo = null;
            if (_seta != null) _seta.SetActive(false);
        }

        /// <summary>Todo quadro: leva a seta para cima do montador, pulando de leve.</summary>
        public static void Quadro()
        {
            if (_seta == null || !_seta.activeSelf) return;
            if (_alvo == null || !_alvo.isAlive() || Time.unscaledTime > _ate) { Esconder(); return; }
            Vector2 p = _alvo.current_position;
            float pulo = Mathf.Abs(Mathf.Sin(Time.unscaledTime * 5f)) * 1.2f;
            float altura = Cavalgada.EstaMontado(_alvo) ? 7f : 3f; // montado: fica acima do desenho do dragão
            _seta.transform.position = new Vector3(p.x, p.y + altura + pulo, 0f);
            // pisca um pouco nos últimos 2 segundos, avisando que vai sumir
            float resta = _ate - Time.unscaledTime;
            _render.color = resta < 2f && Mathf.Repeat(Time.unscaledTime * 4f, 1f) < .35f ? new Color(1, 1, 1, .3f) : Color.white;
        }

        static void Criar()
        {
            if (_seta != null) return;
            _seta = new GameObject("CasaTargaryen_SetaMontador");
            Object.DontDestroyOnLoad(_seta);
            _render = _seta.AddComponent<SpriteRenderer>();
            _render.sprite = SpriteSeta();
            _render.sortingLayerID = PatchDragao.CamadaTopo();
            _render.sortingOrder = 30010; // acima dos dragões (30000)
        }

        // seta para baixo, vermelho Targaryen com contorno escuro (desenhada no código, sem arquivo)
        static Sprite SpriteSeta()
        {
            if (_sprite != null) return _sprite;
            string[] desenho =
            {
                "..XXXXXXX..",
                "..XRRRRRX..",
                "..XRRRRRX..",
                "..XRRRRRX..",
                "XXXRRRRRXXX",
                ".XRRRRRRRX.",
                "..XRRRRRX..",
                "...XRRRX...",
                "....XRX....",
                ".....X.....",
            };
            int w = desenho[0].Length, h = desenho.Length;
            var cores = new Color32[w * h];
            var vermelho = new Color32(205, 25, 30, 255);
            var contorno = new Color32(25, 10, 10, 255);
            for (int y = 0; y < h; y++)
                for (int x = 0; x < w; x++)
                {
                    char c = desenho[y][x];
                    // a textura começa por baixo: a primeira linha do desenho é a de cima
                    cores[(h - 1 - y) * w + x] = c == 'R' ? vermelho : c == 'X' ? contorno : new Color32(0, 0, 0, 0);
                }
            var tex = new Texture2D(w, h, TextureFormat.RGBA32, false) { filterMode = FilterMode.Point, wrapMode = TextureWrapMode.Clamp };
            tex.SetPixels32(cores);
            tex.Apply();
            // ponta da seta embaixo; 4 pixels por casa: a seta tem umas 3 casas de largura
            _sprite = Sprite.Create(tex, new Rect(0, 0, w, h), new Vector2(.5f, 0f), 4f);
            return _sprite;
        }
    }
}
