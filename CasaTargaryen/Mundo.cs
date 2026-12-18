using System;
using System.IO;
using System.Linq;
using HarmonyLib;

namespace CasaTargaryen
{
    /// <summary>
    /// Cada mundo tem os seus próprios arquivos (linhagem e genes), na pasta "mundos/NOME DO MUNDO" do mod.
    /// Antes tudo ficava num arquivo só: trocar de save misturava dragões e donos de mundos diferentes
    /// (o jogo repete os números dos bonecos em cada mundo) e o primeiro salvamento apagava os dados do outro mundo.
    /// - Antes de carregar um save ou gerar um mundo novo: grava o mundo atual e esquece tudo da memória.
    /// - Depois que o mundo novo termina de carregar: lê os arquivos dele.
    /// </summary>
    public static class Mundo
    {
        static string _chave;      // nome (limpo) do mundo aberto agora; null = nenhum
        static string _pastaMod;

        static bool _esperando;    // o jogo está trocando de mundo
        static float _esperandoDesde;

        public static string Chave => _chave;

        /// <summary>O jogo terminou de carregar/gerar o mundo: pode abrir os dados dele.</summary>
        public static void Carregou() { _esperando = false; }

        public static void Iniciar(string pastaMod) { _pastaMod = pastaMod; }

        // map_stats não é público no jogo: lido por reflexão (como o Interno.cs faz)
        static readonly System.Reflection.FieldInfo fStats = AccessTools.Field(typeof(MapBox), "map_stats");
        static string _nomeVisto, _chaveVista; // para não limpar o nome toda hora (roda todo quadro)

        /// <summary>Nome do mundo do jogo, limpo para virar nome de pasta.</summary>
        static string ChaveAtual()
        {
            string nome = null;
            try { nome = (fStats?.GetValue(World.world) as MapStats)?.name; } catch { }
            if (_chaveVista != null && nome == _nomeVisto) return _chaveVista;
            _nomeVisto = nome;
            _chaveVista = Limpar(nome);
            return _chaveVista;
        }

        static string Limpar(string nome)
        {
            if (string.IsNullOrWhiteSpace(nome)) nome = "sem_nome";
            char[] proibidos = Path.GetInvalidFileNameChars();
            nome = new string(nome.Trim().Select(c => proibidos.Contains(c) ? '_' : c).ToArray());
            if (nome.Length > 60) nome = nome.Substring(0, 60);
            return nome;
        }

        static string PastaDo(string chave) => Path.Combine(_pastaMod ?? "", "mundos", chave);

        /// <summary>Chamado no começo de cada quadro do mod. false = ainda não há mundo pronto (o mod espera).</summary>
        public static bool Pronto()
        {
            if (World.world == null || Config.worldLoading || World.world.units == null) return false;
            // trocando de mundo: espera o jogo terminar de carregar (senão o nome ainda é do mundo velho).
            // Se o aviso de "terminou" não vier, segue depois de 15 s.
            if (_esperando && UnityEngine.Time.realtimeSinceStartup - _esperandoDesde < 15f) return false;
            _esperando = false;
            string chave = ChaveAtual();
            if (_chave == null) { Abrir(chave); return true; }
            if (chave != _chave)
            {
                // mesmo mundo, só renomeado (sem carregar nada): os dados passam para a pasta do nome novo
                ModClass.Info("Mundo renomeado de '" + _chave + "' para '" + chave + "': dados da Casa Targaryen movidos.");
                ModClass.SalvarAgora();                 // 1) grava tudo na pasta do nome antigo
                CopiarArquivos(PastaDo(_chave), PastaDo(chave)); // 2) copia para a pasta do nome novo
                _chave = chave;
                BancoGenes.Iniciar(PastaDo(chave));     // 3) passa a usar a pasta nova (lendo o que foi copiado)
                Linhagem.Iniciar(PastaDo(chave));
            }
            return true;
        }

        static void CopiarArquivos(string de, string para)
        {
            try
            {
                Directory.CreateDirectory(para);
                foreach (string nome in new[] { "linhagem.txt", "genes_dragoes.txt" })
                {
                    string origem = Path.Combine(de, nome);
                    if (File.Exists(origem)) File.Copy(origem, Path.Combine(para, nome), true);
                }
            }
            catch (Exception e) { ModClass.Erro("Não consegui copiar os dados do mundo renomeado: " + e.Message); }
        }

        static void Abrir(string chave)
        {
            _chave = chave;
            string pasta = PastaDo(chave);
            Directory.CreateDirectory(pasta);
            Migrar(pasta);
            BancoGenes.Iniciar(pasta);
            Linhagem.Iniciar(pasta);
            ModClass.Info("Casa Targaryen: dados do mundo '" + chave + "' carregados.");
        }

        /// <summary>Versões antigas guardavam tudo na pasta do mod: o primeiro mundo aberto fica com esses arquivos.</summary>
        static void Migrar(string pasta)
        {
            try
            {
                foreach (string nome in new[] { "linhagem.txt", "genes_dragoes.txt" })
                {
                    string antigo = Path.Combine(_pastaMod ?? "", nome), novo = Path.Combine(pasta, nome);
                    if (File.Exists(antigo) && !File.Exists(novo))
                    {
                        File.Move(antigo, novo);
                        ModClass.Info("Arquivo antigo " + nome + " passou para o mundo '" + Path.GetFileName(pasta) + "'.");
                    }
                }
            }
            catch (Exception e) { ModClass.Erro("Não consegui mover os arquivos antigos: " + e.Message); }
        }

        /// <summary>O jogo vai trocar de mundo: grava o atual (na hora, sem segundo plano) e esquece tudo.</summary>
        public static void Fechar()
        {
            _esperando = true;
            _esperandoDesde = UnityEngine.Time.realtimeSinceStartup;
            if (_chave == null) return;
            try
            {
                if (World.world != null && !Config.worldLoading) ModClass.SalvarAgora();
            }
            catch (Exception e) { ModClass.Erro("Erro ao salvar antes de trocar de mundo: " + e.Message); }
            _chave = null;
            ModClass.ZerarMundo();
        }
    }

    // ---- ganchos do jogo: antes de carregar save / gerar mundo novo ----

    [HarmonyPatch(typeof(SaveManager), "loadData")]
    public static class PatchFecharAoCarregar
    {
        static void Prefix() { try { Mundo.Fechar(); } catch { } }
    }

    [HarmonyPatch(typeof(SaveManager), "prepareLoading")]
    public static class PatchFecharAoPreparar
    {
        static void Prefix() { try { Mundo.Fechar(); } catch { } }
    }

    [HarmonyPatch(typeof(MapBox), "generateNewMap")]
    public static class PatchFecharAoGerar
    {
        static void Prefix() { try { Mundo.Fechar(); } catch { } }
    }

    // depois: o mundo (save ou novo) terminou de carregar
    [HarmonyPatch(typeof(MapBox), "finishingUpLoading")]
    public static class PatchMundoCarregado
    {
        static void Postfix() { try { Mundo.Carregou(); } catch { } }
    }

    [HarmonyPatch(typeof(MapBox), "addClearWorld")]
    public static class PatchFecharAoLimpar
    {
        static void Prefix() { try { Mundo.Fechar(); } catch { } }
    }
}
