using System;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using UnityEngine;

namespace CasaTargaryen
{
    /// <summary>
    /// Várias Casas Targaryen e a Dança dos Dragões.
    /// - Uma casa só: "Casa Targaryen". Duas ou mais: "Targaryen (Pretos)", "Targaryen (Verdes)"... pela ordem de fundação.
    /// - Dragões com cavaleiro de casas Targaryen em guerra duelam até a morte quando se encontram.
    /// </summary>
    public static class Danca
    {
        static readonly string[] CORES = { "Pretos", "Verdes", "Dourados", "Azuis", "Prateados", "Vermelhos", "Brancos" };
        public static readonly List<long> Casas = new List<long>(); // ids dos reinos, na ordem de fundação

        public static float DISTANCIA_DUELO = 10f;
        public static float CHANCE_AMBOS_MORREM = 0.2f;
        static readonly Dictionary<long, float> _esperaDuelo = new Dictionary<long, float>();

        static readonly MethodInfo mGolpeFatal = AccessTools.Method(typeof(Actor), "getHitFullHealth", new[] { typeof(AttackType) });

        // ---------------- nomes das casas ----------------
        public static void AtualizarCasas(List<Kingdom> targaryens, HashSet<long> semRei)
        {
            var vivos = new HashSet<long>(semRei);
            foreach (var k in targaryens) vivos.Add(k.getID());
            Casas.RemoveAll(id => !vivos.Contains(id));
            foreach (var k in targaryens) if (!Casas.Contains(k.getID())) Casas.Add(k.getID());

            // cor fixa de cada casa (antes era pela ordem: quando uma casa caía, as outras trocavam de cor)
            foreach (long id in new List<long>(_cor.Keys)) if (!Casas.Contains(id)) _cor.Remove(id);

            foreach (var k in targaryens)
            {
                string cor = CorDe(k);
                string nome = Casas.Count <= 1 ? "Casa Targaryen" : "Targaryen (" + cor + ")";
                if (k.name != nome)
                {
                    bool nova = k.name == null || !k.name.Contains("Targaryen");
                    if (nova && k.name != null) _nomeOriginal[k.getID()] = k.name; // para devolver se a casa cair
                    k.setName(nome, true);
                    if (nova) ModClass.Aviso("Uma nova casa foi fundada: " + nome + "!");
                }
            }
        }

        static readonly Dictionary<long, string> _cor = new Dictionary<long, string>();
        static readonly Dictionary<long, string> _nomeOriginal = new Dictionary<long, string>();

        /// <summary>A cor da casa: a que ela já tem no nome (vem do save) ou a primeira livre.</summary>
        static string CorDe(Kingdom k)
        {
            long id = k.getID();
            if (_cor.TryGetValue(id, out string c)) return c;
            foreach (string x in CORES)
                if (k.name != null && k.name.Contains("(" + x + ")") && !_cor.ContainsValue(x)) { _cor[id] = x; return x; }
            foreach (string x in CORES)
                if (!_cor.ContainsValue(x)) { _cor[id] = x; return x; }
            _cor[id] = CORES[CORES.Length - 1];
            return _cor[id];
        }

        /// <summary>
        /// Reino que ainda se chama "Targaryen" mas não é mais uma casa (o rei agora é de fora do sangue):
        /// tira o nome Targaryen e avisa que a casa perdeu o trono. Antes o nome ficava para sempre.
        /// </summary>
        public static void Destronadas()
        {
            foreach (Kingdom k in World.world.kingdoms.list)
            {
                if (k == null || !k.isAlive() || !k.isCiv() || EhCasaTargaryen(k)) continue;
                if (k.name == null || !k.name.Contains("Targaryen")) continue;
                string antigo = k.name;
                string nome = _nomeOriginal.TryGetValue(k.getID(), out string n) && !n.Contains("Targaryen")
                    ? n
                    : "Reino de " + (k.capital != null && !string.IsNullOrEmpty(k.capital.name) ? k.capital.name : "Ninguém");
                k.setName(nome, true);
                _nomeOriginal.Remove(k.getID());
                string rei = k.king != null && k.king.isAlive() ? k.king.getName() : null;
                ModClass.Aviso(antigo + " perdeu o trono" +
                    (rei != null ? ": " + rei + ", sem o sangue do dragão, agora reina" : "") +
                    ". O reino passa a se chamar " + nome + ".");
            }
        }

        /// <summary>Troca de mundo: esquece as esperas de duelo (a lista de casas vem do arquivo do mundo).</summary>
        public static void Zerar() { _esperaDuelo.Clear(); _cor.Clear(); _nomeOriginal.Clear(); }

        public static bool EhCasaTargaryen(Kingdom k) => k != null && Casas.Contains(k.getID());

        // ---------------- duelos ----------------
        public static void Duelos(Dictionary<long, Actor> dragoes, Dictionary<long, Actor> donoDoDragao)
        {
            var montados = new List<Actor>();
            foreach (var d in dragoes.Values)
                if (d != null && d.isAlive() && d.kingdom != null && d.current_tile != null) montados.Add(d);

            for (int i = 0; i < montados.Count; i++)
                for (int j = i + 1; j < montados.Count; j++)
                {
                    Actor a = montados[i], b = montados[j];
                    if (!a.isAlive() || !b.isAlive()) continue;
                    if (a.kingdom == b.kingdom || !EhCasaTargaryen(a.kingdom) || !EhCasaTargaryen(b.kingdom)) continue;
                    if (!a.kingdom.isInWarWith(b.kingdom)) continue;
                    if (Tempo.Agora < Espera(a) || Tempo.Agora < Espera(b)) continue;
                    int dx = a.current_tile.x - b.current_tile.x, dy = a.current_tile.y - b.current_tile.y;
                    if (dx * dx + dy * dy > DISTANCIA_DUELO * DISTANCIA_DUELO) continue;
                    Duelar(a, b, donoDoDragao);
                }
        }

        static float Espera(Actor d) => _esperaDuelo.TryGetValue(d.getID(), out float t) ? t : 0f;

        static float Forca(Actor d)
        {
            GenesDragao g = BancoGenes.Obter(d);
            float tamanho = PintorDragao.FatorEstagio(ModClass.EstagioDe(d)) * (.75f + .5f * g[GenesDragao.TAMANHO]);
            float vida = 1f;
            try { vida = d.getHealthRatio(); } catch { }
            return tamanho * (.5f + .5f * vida) * UnityEngine.Random.Range(.8f, 1.2f);
        }

        static void Duelar(Actor a, Actor b, Dictionary<long, Actor> donoDoDragao)
        {
            _esperaDuelo[a.getID()] = Tempo.Agora + 20f; // tempo do mundo
            _esperaDuelo[b.getID()] = Tempo.Agora + 20f;
            donoDoDragao.TryGetValue(a.getID(), out Actor ca);
            donoDoDragao.TryGetValue(b.getID(), out Actor cb);
            string nomeA = a.getName() + (ca != null ? " (" + ca.getName() + ")" : "");
            string nomeB = b.getName() + (cb != null ? " (" + cb.getName() + ")" : "");

            // só cai junto quem está montado: o dono que está a pé, longe dali, não morre pelo duelo do dragão
            if (!Cavalgada.EstaMontado(ca)) ca = null;
            if (!Cavalgada.EstaMontado(cb)) cb = null;

            if (UnityEngine.Random.value < CHANCE_AMBOS_MORREM)
            {
                ModClass.Aviso("Dança dos Dragões: " + nomeA + " e " + nomeB + " se agarraram no ar e caíram juntos!");
                Matar(a); Matar(ca); Matar(b); Matar(cb);
                return;
            }

            bool venceA = Forca(a) >= Forca(b);
            Actor vencedor = venceA ? a : b, perdedor = venceA ? b : a;
            Actor cavPerdedor = venceA ? cb : ca;
            ModClass.Aviso("Dança dos Dragões: " + (venceA ? nomeA : nomeB) + " venceu " + (venceA ? nomeB : nomeA) + "!");
            Matar(perdedor);
            Matar(cavPerdedor); // o cavaleiro cai junto
            try
            {
                int dano = Mathf.RoundToInt(vencedor.getMaxHealth() * .35f);
                vencedor.setHealth(Mathf.Max(1, vencedor.getHealth() - dano), true);
                vencedor.startShake(.3f, .1f, true, true);
            }
            catch { }
        }

        static void Matar(Actor a)
        {
            if (a == null || !a.isAlive()) return;
            try
            {
                if (mGolpeFatal != null) { mGolpeFatal.Invoke(a, new object[] { AttackType.Fire }); if (!a.isAlive()) return; }
            }
            catch { }
            try { a.dieAndDestroy(AttackType.Fire); } catch { }
        }
    }
}
