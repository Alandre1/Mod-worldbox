using System.Collections.Generic;
using System.IO;
using System.Threading;

namespace CasaTargaryen
{
    /// <summary>Grava arquivos em segundo plano, para o jogo não parar enquanto o disco trabalha.</summary>
    public static class Arquivo
    {
        static readonly object _trava = new object();

        /// <summary>true = grava na hora (usado ao trocar de mundo, para o arquivo estar pronto antes de ser lido de novo).</summary>
        public static bool NaHora;

        public static void Gravar(string caminho, List<string> linhas)
        {
            if (string.IsNullOrEmpty(caminho)) return;
            string[] copia = linhas.ToArray(); // a lista pode mudar enquanto grava
            if (NaHora) { Escrever(caminho, copia); return; }
            ThreadPool.QueueUserWorkItem(_ => Escrever(caminho, copia));
        }

        static void Escrever(string caminho, string[] copia)
        {
            lock (_trava)
            {
                try
                {
                    string temp = caminho + ".tmp";
                    File.WriteAllLines(temp, copia);
                    if (File.Exists(caminho)) File.Delete(caminho);
                    File.Move(temp, caminho); // troca de uma vez: arquivo nunca fica pela metade
                }
                catch { }
            }
        }

        /// <summary>Espera terminar qualquer gravação em segundo plano (antes de ler os arquivos).</summary>
        public static void Esperar() { lock (_trava) { } }

        /// <summary>O boneco ainda existe no mundo?</summary>
        public static bool Existe(long id)
        {
            try { Actor a = World.world.units.get(id); return a != null && a.isAlive(); } catch { return true; }
        }
    }
}
