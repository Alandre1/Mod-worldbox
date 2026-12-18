using System.Diagnostics;
using System.Threading;

namespace CasaTargaryen
{
    /// <summary>
    /// Mede o tempo dos "ganchos" do mod dentro do jogo (dano, morte, desenho dos bonecos, exército),
    /// que antes não apareciam no relatório do F8. Usa contadores seguros para várias threads,
    /// porque o jogo pode chamar algumas dessas funções fora da thread principal.
    /// </summary>
    public static class Medidor
    {
        public const int DANO = 0, MORTE = 1, ESCONDER = 2, EXERCITO = 3, ALVO = 4, CASAMENTO = 5, ALVO_DRAGAO = 6, FOGO_DRAGAO = 7, TOTAL = 8;
        static readonly string[] NOMES = { "gancho: dano (getHit)", "gancho: morte (die)", "gancho: esconder montados",
                                           "gancho: segurar exército", "gancho: alvo de ataque", "gancho: casamento",
                                           "gancho: alvo do dragão (hasTarget)", "gancho: fogo do dragão (attackTile)" };
        static readonly long[] _ticks = new long[TOTAL];
        static readonly long[] _vezes = new long[TOTAL];

        public static long Inicio() => Stopwatch.GetTimestamp();

        public static void Fim(int qual, long inicio)
        {
            Interlocked.Add(ref _ticks[qual], Stopwatch.GetTimestamp() - inicio);
            Interlocked.Increment(ref _vezes[qual]);
        }

        /// <summary>Passa o que foi medido para o relatório do F8 e zera.</summary>
        public static void Descarregar()
        {
            for (int i = 0; i < TOTAL; i++)
            {
                long t = Interlocked.Exchange(ref _ticks[i], 0);
                long n = Interlocked.Exchange(ref _vezes[i], 0);
                if (n == 0) continue;
                ModClass.Medir(NOMES[i], t * 1000.0 / Stopwatch.Frequency);
            }
        }
    }
}
