using System.Text;
using UnityEngine;
using CS16Importer;

namespace BhopGame.Maps
{
    /// <summary>
    /// Harita yuklenince, importer'in biraktigi entity bilgilerine bakip
    /// oyun bilesenlerini takar. Tek yer — yeni bir entity turu desteklenecegi zaman
    /// sadece buraya bir satir eklenir.
    ///
    /// Importer her entity'ye <see cref="BSPEntityInfo"/> koyuyor ve orijinal
    /// anahtarlari (speed, angles, health, lip...) aynen sakliyor. Biz onlari okuyup
    /// davranisa ceviriyoruz.
    /// </summary>
    public static class MapEntityBinder
    {
        /// <summary>Bir sahnedeki baglama sonucu — denetim icin sayilar.</summary>
        public struct Result
        {
            public int Ladders;
            public int Pushes;
            public int Breakables;
            public int Doors;
            public int Buttons;
            public int Total;

            public override string ToString()
            {
                return string.Format(
                    "merdiven={0} itme={1} kirilabilir={2} kapi={3} dugme={4} (toplam entity={5})",
                    Ladders, Pushes, Breakables, Doors, Buttons, Total);
            }
        }

        /// <summary>Sahnedeki tum entity'leri gezip bilesenleri takar.</summary>
        public static Result BindAll()
        {
            var r = new Result();

            var infos = Object.FindObjectsByType<BSPEntityInfo>(FindObjectsInactive.Include,
                                                                FindObjectsSortMode.None);
            r.Total = infos.Length;

            for (int i = 0; i < infos.Length; i++)
            {
                var info = infos[i];
                if (info == null || string.IsNullOrEmpty(info.ClassName)) continue;

                switch (info.ClassName.ToLowerInvariant())
                {
                    case "func_ladder":
                        if (Ensure<MapLadder>(info) != null) r.Ladders++;
                        break;

                    case "trigger_push":
                    {
                        var push = Ensure<MapPush>(info);
                        // Hizi/yonu okunamayan bir trigger_push ise bileseni geri al —
                        // sifir hizli bir itme hacmi sessizce hicbir sey yapmaz, kafa karistirir.
                        if (push != null && push.ConfigureFrom(info)) r.Pushes++;
                        else if (push != null) Object.DestroyImmediate(push);
                        break;
                    }

                    case "func_breakable":
                    case "func_pushable":
                    {
                        var b = Ensure<MapBreakable>(info);
                        if (b != null) { b.ConfigureFrom(info); r.Breakables++; }
                        break;
                    }

                    case "func_door":
                    case "func_door_rotating":
                    {
                        var d = Ensure<MapDoor>(info);
                        if (d != null) { d.ConfigureFrom(info); r.Doors++; }
                        break;
                    }

                    case "func_button":
                    case "func_rot_button":
                    {
                        var btn = Ensure<MapButton>(info);
                        if (btn != null) { btn.ConfigureFrom(info); r.Buttons++; }
                        break;
                    }
                }
            }

            return r;
        }

        /// <summary>
        /// Sahnedeki entity siniflarinin dokumu — hangi turden kac tane var.
        /// "Bu haritada ne var?" sorusunu tahminle degil sayiyla cevaplar.
        /// </summary>
        public static string Census()
        {
            var counts = new System.Collections.Generic.Dictionary<string, int>();
            var infos = Object.FindObjectsByType<BSPEntityInfo>(FindObjectsInactive.Include,
                                                                FindObjectsSortMode.None);
            foreach (var info in infos)
            {
                if (info == null) continue;
                string key = string.IsNullOrEmpty(info.ClassName) ? "(bos)" : info.ClassName;
                int c;
                counts.TryGetValue(key, out c);
                counts[key] = c + 1;
            }

            var keys = new System.Collections.Generic.List<string>(counts.Keys);
            keys.Sort((a, b) => counts[b].CompareTo(counts[a]));

            var sb = new StringBuilder();
            sb.AppendLine("entity turleri (" + infos.Length + " adet):");
            foreach (var k in keys) sb.AppendLine("  " + counts[k].ToString().PadLeft(4) + "  " + k);
            return sb.ToString();
        }

        static T Ensure<T>(BSPEntityInfo info) where T : Component
        {
            var existing = info.GetComponent<T>();
            if (existing != null) return existing;
            return info.gameObject.AddComponent<T>();
        }
    }
}
