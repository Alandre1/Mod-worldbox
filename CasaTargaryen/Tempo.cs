using UnityEngine;

namespace CasaTargaryen
{
    /// <summary>
    /// Relógio do MUNDO (não o relógio real): acelera junto com a velocidade do jogo (x5, x40...) e para quando pausado.
    /// Antes os voos e rasantes usavam o relógio real: acelerando, o dragão ficava lento em relação ao mundo,
    /// pulava casas sem soltar fogo, e com o jogo pausado continuava voando e queimando.
    /// </summary>
    public static class Tempo
    {
        static double _ultimo = -1;
        static float _agora;

        /// <summary>Quanto tempo do mundo passou desde o último quadro (0 se pausado).</summary>
        public static float Delta { get; private set; }

        /// <summary>Tempo do mundo acumulado (para esperas e limites das missões).</summary>
        public static float Agora => _agora;

        static float _ultimoAvanco;

        /// <summary>O mundo está parado (pausado): o tempo do mundo não anda há mais de 0,3 s.</summary>
        public static bool Pausado => Time.unscaledTime - _ultimoAvanco > 0.3f;

        /// <summary>Chamado uma vez por quadro, antes de mover os dragões.</summary>
        public static void Atualizar()
        {
            double t;
            try { t = World.world.getCurWorldTime(); } catch { Delta = 0f; return; }
            if (_ultimo < 0 || t < _ultimo) { _ultimo = t; Delta = 0f; return; } // primeiro quadro, ou outro mundo/save
            double d = t - _ultimo;
            _ultimo = t;
            if (d > 0) _ultimoAvanco = Time.unscaledTime;
            // um pulo enorme (carregou save, travou): não deixa o dragão atravessar o mapa num quadro
            Delta = d > 3.0 ? 0f : (float)d;
            _agora += Delta;
        }

        public static void Zerar() { _ultimo = -1; Delta = 0f; }
    }
}
