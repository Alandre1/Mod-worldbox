using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEngine;

namespace CasaTargaryen
{
    /// <summary>
    /// Legítimos e bastardos da Casa Targaryen.
    /// - Legítimo: filho de pais casados (amantes um do outro) -> sobrenome Targaryen, traço Sangue do Dragão.
    /// - Bastardo: filho de pais não casados -> sobrenome Snow,
    ///   traço Semente do Dragão (não passa para os filhos). Pode reivindicar dragão sem dono.
    /// - O rei às vezes legitima um bastardo; a chance é maior quando o bastardo conquista um dragão.
    /// </summary>
    public static class Linhagem
    {
        public const string SEMENTE_ID = "semente_do_dragao";
        public const string SOBRENOME = "Targaryen";

        public static float CHANCE_LEGITIMAR = 0.02f;          // por bastardo, a cada minuto
        public static float CHANCE_LEGITIMAR_DRAGAO = 0.25f;   // ao conquistar um dragão

        static readonly Dictionary<long, char> _status = new Dictionary<long, char>(); // 'L' legítimo, 'B' bastardo
        static readonly List<KeyValuePair<long, long>> _vinculosSalvos = new List<KeyValuePair<long, long>>();
        /// <summary>Quem já teve um dragão alguma vez (dragão novo só nasce para quem nunca teve).</summary>
        public static readonly HashSet<long> JaTeve = new HashSet<long>();
        static string _arquivo;
        static bool _mudou, _vinculosRestaurados;

        // ---------------- traço do bastardo ----------------
        public static ActorTrait TracoSemente;

        public static void CriarTracoSemente()
        {
            var t = new ActorTrait();
            TracoSemente = t;
            t.id = SEMENTE_ID;
            t.group_id = "special";
            t.path_icon = "ui/Icons/actor_traits/iconDragonslayer";
            t.rarity = Rarity.R2_Epic;
            t.rate_inherit = 0;   // bastardo não passa o sangue
            t.rate_birth = 0;
            t.can_be_given = true;
            t.can_be_removed = true;
            t.base_stats = new BaseStats();
            try { t.base_stats["health"] = 30f; t.base_stats["damage"] = 6f; } catch { }
            AssetManager.traits.add(t);
            t.unlock(true);
            LocalizedTextManager.add("trait_" + SEMENTE_ID, "Semente do Dragão", true, null, false);
            LocalizedTextManager.add("trait_" + SEMENTE_ID + "_info", "Bastardo de sangue valiriano. Pode reivindicar um dragão sem cavaleiro.", true, null, false);
            LocalizedTextManager.add(SEMENTE_ID, "Semente do Dragão", true, null, false);
        }

        // ---------------- salvar / carregar ----------------
        public static void Iniciar(string pasta)
        {
            _arquivo = Path.Combine(pasta, "linhagem.txt");
            Arquivo.Esperar();              // não lê o arquivo enquanto ele ainda está sendo gravado
            _vinculosRestaurados = false;   // mundo novo: devolve os dragões aos donos de novo
            _mudou = false;
            _status.Clear(); _vinculosSalvos.Clear(); JaTeve.Clear(); Historico.Limpar(); Arvore.Limpar(); Danca.Casas.Clear();
            if (!File.Exists(_arquivo)) return;
            foreach (string l in File.ReadAllLines(_arquivo))
            {
                var p = l.Split(';');
                try
                {
                    if (p[0] == "S" && p.Length >= 3) _status[long.Parse(p[1])] = p[2][0];
                    else if (p[0] == "C" && p.Length >= 2) Danca.Casas.Add(long.Parse(p[1]));
                    else if (p[0] == "H") Historico.Ler(p);
                    else if (p[0] == "P") Arvore.Ler(p);
                    else if (p[0] == "T" && p.Length >= 2) JaTeve.Add(long.Parse(p[1]));
                    else if (p[0] == "V" && p.Length >= 3) _vinculosSalvos.Add(new KeyValuePair<long, long>(long.Parse(p[1]), long.Parse(p[2])));
                }
                catch { }
            }
        }

        public static void Salvar(Dictionary<long, Actor> dragoes)
        {
            if (_arquivo == null) return;
            var l = new List<string>();
            // quem já morreu sai do arquivo (senão ele cresce para sempre)
            var mortos = new List<long>();
            foreach (var s in _status) if (!Arquivo.Existe(s.Key)) mortos.Add(s.Key);
            foreach (long id in mortos) _status.Remove(id);
            JaTeve.RemoveWhere(id => !Arquivo.Existe(id));
            Historico.Podar();
            foreach (var c in Danca.Casas) l.Add("C;" + c);
            foreach (var s in _status) l.Add("S;" + s.Key + ";" + s.Value);
            foreach (var v in dragoes) if (v.Value != null && v.Value.isAlive()) l.Add("V;" + v.Key + ";" + v.Value.getID());
            foreach (long t in JaTeve) l.Add("T;" + t);
            Historico.Salvar(l);
            Arvore.Salvar(l);
            Arquivo.Gravar(_arquivo, l);
            _mudou = false;
        }

        public static bool Mudou => _mudou;

        /// <summary>Depois de carregar o mundo, devolve cada dragão ao seu cavaleiro.</summary>
        public static void RestaurarVinculos()
        {
            if (_vinculosRestaurados) return;
            _vinculosRestaurados = true;
            int n = 0;
            foreach (var v in _vinculosSalvos)
            {
                Actor dono = World.world.units.get(v.Key), dragao = World.world.units.get(v.Value);
                if (dono == null || dragao == null || !dono.isAlive() || !dragao.isAlive()) continue;
                // segurança: o número salvo tem que ser mesmo de um dragão (e o dono não pode ser um dragão)
                if (dragao.asset == null || dragao.asset.id != "dragon") continue;
                if (dono.asset != null && dono.asset.id == "dragon") continue;
                ModClass.Vincular(dono, dragao, "já era o dono");
                n++;
            }
            if (n > 0) ModClass.Info(n + " cavaleiros reencontraram seus dragões.");
        }

        // ---------------- quem é legítimo ----------------
        public static bool EhLegitimo(Actor a) => a != null && _status.TryGetValue(a.getID(), out char s) && s == 'L';
        public static bool EhBastardo(Actor a) => a != null && _status.TryGetValue(a.getID(), out char s) && s == 'B';

        static List<Actor> Pais(Actor a)
        {
            var l = new List<Actor>();
            try { foreach (Actor p in a.getParents()) if (p != null) l.Add(p); } catch { }
            return l;
        }

        /// <summary>Decide uma vez se quem tem o sangue é legítimo ou bastardo.</summary>
        static void Classificar(Actor a)
        {
            if (_status.ContainsKey(a.getID())) return;
            var pais = Pais(a);
            bool algumPaiComSangue = pais.Any(p => p.hasTrait(ModClass.TRAIT_ID) || p.hasTrait(SEMENTE_ID));
            // só é bastardo se os dois pais são conhecidos e não são um casal
            // (se um dos pais já morreu e sumiu do jogo, o filho fica como legítimo)
            bool casados = pais.Count < 2 || pais[0].lover == pais[1] || pais[1].lover == pais[0];
            // filho de Targaryen com alguém de fora pode nascer sem o sangue
            if (algumPaiComSangue && casados && Casamento.PerdeuOSangue(a, pais)) return;
            // fundador (sangue dado pelo jogador) ou filho de casal: legítimo
            if (!algumPaiComSangue || casados) TornarLegitimo(a, false);
            else TornarBastardo(a);
        }

        public static void TornarLegitimo(Actor a, bool legitimacao)
        {
            _status[a.getID()] = 'L';
            _mudou = true;
            if (a.hasTrait(SEMENTE_ID)) a.removeTrait(SEMENTE_ID);
            if (!a.hasTrait(ModClass.TRAIT_ID)) a.addTrait(ModClass.TRAIT_ID, false);
            DefinirSobrenome(a, SOBRENOME);
            if (legitimacao)
            {
                string rei = a.kingdom != null && a.kingdom.king != null ? a.kingdom.king.getName() : "O rei";
                ModClass.Info(rei + " legitimou " + a.getName() + "! Agora é um Targaryen.");
            }
        }

        static void TornarBastardo(Actor a)
        {
            _status[a.getID()] = 'B';
            _mudou = true;
            if (a.hasTrait(ModClass.TRAIT_ID)) a.removeTrait(ModClass.TRAIT_ID);
            if (!a.hasTrait(SEMENTE_ID)) a.addTrait(SEMENTE_ID, false);
            DefinirSobrenome(a, SobrenomeBastardo(a));
        }

        // todo bastardo é Snow (antes variava pela região: Waters, Rios, Sand...). O traço Semente do Dragão continua.
        public const string SOBRENOME_BASTARDO = "Snow";
        static string SobrenomeBastardo(Actor a) => SOBRENOME_BASTARDO;

        // ---------------- nomes ----------------
        public static string PrimeiroNome(string nome)
        {
            if (string.IsNullOrEmpty(nome)) return "";
            int sp = nome.IndexOf(' ');
            return sp > 0 ? nome.Substring(0, sp) : nome;
        }

        public static void DefinirSobrenome(Actor a, string sobrenome)
        {
            string novo = PrimeiroNome(a.getName()) + " " + sobrenome;
            if (a.getName() != novo) a.setName(novo, true);
            NomearFamilia(a, sobrenome);
        }

        /// <summary>A família que aparece na ficha do boneco também leva o nome da casa.
        /// Targaryen legítimo sempre vence: uma família já Targaryen não vira Snow por causa de um bastardo.</summary>
        static void NomearFamilia(Actor a, string sobrenome)
        {
            try
            {
                var fam = a.family;
                if (fam == null) return;
                string atual = fam.name;
                if (atual == sobrenome) return;
                if (atual == SOBRENOME && sobrenome != SOBRENOME) return;
                fam.setName(sobrenome, true);
            }
            catch { }
        }

        public static string SobrenomeAtual(Actor a) => EhBastardo(a) ? SobrenomeBastardo(a) : SOBRENOME;

        // ---------------- ciclo ----------------
        /// <summary>Procura no mundo todos os que têm o sangue e classifica os novos.</summary>
        public static void Atualizar()
        {
            List<Actor> todos = World.world.units.getSimpleList();
            for (int i = 0; i < todos.Count; i++)
            {
                Actor a = todos[i];
                if (a == null || !a.isAlive()) continue;
                if (!a.hasTrait(ModClass.TRAIT_ID) && !a.hasTrait(SEMENTE_ID)) continue;
                Classificar(a);
                if (!a.hasTrait(ModClass.TRAIT_ID) && !a.hasTrait(SEMENTE_ID)) continue; // nasceu sem o sangue
                // mantém o sobrenome certo (o jogo às vezes renomeia)
                DefinirSobrenome(a, SobrenomeAtual(a));
                Arvore.Registrar(a, EhBastardo(a) ? 'B' : 'L');
            }
            Arvore.FimDaVarredura();
        }

        /// <summary>Bastardos adultos do reino reivindicam dragões sem dono; o rei às vezes os legitima.</summary>
        public static void CuidarDosBastardos(Kingdom k, bool vezDeLegitimar)
        {
            foreach (Actor a in k.getUnits())
            {
                if (a == null || !a.isAlive() || !EhBastardo(a)) continue;

                if (vezDeLegitimar && UnityEngine.Random.value < CHANCE_LEGITIMAR)
                {
                    TornarLegitimo(a, true);
                    continue;
                }
                if (!a.isAdult()) continue;
                if (ModClass.TemDragao(a, out Actor meu)) { Cavalgada.Decidir(a, meu, k); continue; }

                Actor dragao = ModClass.AdotarDragaoSolto(a, k);
                if (dragao == null) continue;
                ModClass.Vincular(a, dragao, "reivindicou (bastardo)");
                ModClass.Info(a.getName() + ", Semente do Dragão, conquistou o dragão " + dragao.getName() + "!");
                if (UnityEngine.Random.value < CHANCE_LEGITIMAR_DRAGAO) TornarLegitimo(a, true);
            }
        }
    }
}
