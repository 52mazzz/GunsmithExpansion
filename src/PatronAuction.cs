using System;
using System.Collections.Generic;
using System.Collections;
using System.Text;
using UnityEngine;
using Random = System.Random;
using Cond = ItemFeatureList.EquipmentCondition;

namespace GunsmithExpansion
{
    /// <summary>
    /// The Patron's auction house and gallery. The auction house is an evening location (ModHelper.AddAfterhourLocation),
    /// found once his circle III opens and open on Saturday nights: a paid entry, then three lots drawn from the day, each
    /// sold by ascending bids against a collector whose hidden limit is drawn from the lot's estimate. Won lots reach the
    /// store on the way home. The gallery shows the pieces given to him; each closed circle sends one of the game's
    /// upper-level gun buyers more often.
    /// </summary>
    internal static class PatronAuction
    {
        public static readonly int[] GALLERY_DAYS = { 7, 6, 5, 4 };   // by closed circles

        private const string KEY_GALLERY = "patron_gallery";          // gun ids given to him, in order
        private const string KEY_GALLERY_NAMES = "patron_gallery_names";  // their names when given, one per line
        private const string KEY_GALLERY_NEXT = "patron_gallery_next_day";

        private static int galleryDay = -1;
        internal static void Forget()
        {
            galleryDay = -1;
        }

        // ---- state --------------------------------------------------------------------------------

        private static int GetInt(string key, int def) => ModHelper.GetModDataInt(Gsx.MOD_ID, key, def);
        private static void SetInt(string key, int value) => ModHelper.SetModDataInt(Gsx.MOD_ID, key, value);
        private static string GetStr(string key) => ModHelper.GetModData(Gsx.MOD_ID, key, "") ?? "";
        private static void SetStr(string key, string value) => ModHelper.SetModData(Gsx.MOD_ID, key, value);

        /// <summary>The item's name in the current language; another mod's gun has no "Item" entry: its saved name then.</summary>
        internal static string ItemName(string id, string fallback = null)
        {
            string name = id.StartsWith("gsx_", StringComparison.Ordinal) ? Gsx.L(id + "_name")
                : LocHelper.GetLocalizedOrDefault("Item", "item_" + id + "_name", string.IsNullOrEmpty(fallback) ? id : fallback);
            return name.TrimEnd('.', ' ');
        }

        // ---- gallery ------------------------------------------------------------------------------

        /// <summary>A piece given to him (Patron.Advance).</summary>
        internal static void Record(GameItem gun)
        {
            string s = GetStr(KEY_GALLERY);
            SetStr(KEY_GALLERY, (s.Length > 0 ? s + "," : "") + gun.identifier);
            string n = GetStr(KEY_GALLERY_NAMES);   // names as given, for guns of other mods
            SetStr(KEY_GALLERY_NAMES, (s.Length > 0 ? n + "\n" : "") + (gun.name ?? "").Replace("\n", " "));
        }

        private static int Closed => Patron.Done ? 4 : Math.Max(0, Patron.Circle - 1);

        internal static string GalleryText(bool list)
        {
            var body = new StringBuilder(Gsx.L("patron_gallery_head", Patron.Piece, Patron.PieceCount));
            int closed = Closed;
            body.Append('\n').Append(closed > 0 ? Gsx.L("patron_gallery_bonus", GALLERY_DAYS[closed - 1]) : Gsx.L("patron_gallery_none"));
            if (list)   // one line: the slip's body is a fixed text box (PaperUIManager.OpenGeneralSlipUI)
            {
                var names = new List<string>();
                string[] saved = GetStr(KEY_GALLERY_NAMES).Split('\n');
                string[] ids = GetStr(KEY_GALLERY).Split(new[] { ',' }, StringSplitOptions.RemoveEmptyEntries);
                for (int i = 0; i < ids.Length; i++) names.Add(ItemName(ids[i], i < saved.Length ? saved[i] : null));
                if (names.Count > 0) body.Append('\n').Append(string.Join(", ", names));
            }
            return body.ToString();
        }

        /// <summary>The end of his list: the auction house line, then the gallery.</summary>
        internal static string SlipEnd()
        {
            return GalleryText(true);
        }

        /// <summary>A buyer who saw the player's work in the gallery: the game's upper-level gun buyer.</summary>
        internal static void AddVisitor(StoreClientManager manager, int day)
        {
            int closed = Closed;
            if (closed <= 0 || galleryDay == day) return;
            int every = GALLERY_DAYS[closed - 1];
            int next = GetInt(KEY_GALLERY_NEXT, -1);
            if (next < 0 || next > day + every)   // first closed circle, or a shorter wait after a new one
            {
                SetInt(KEY_GALLERY_NEXT, day + every);
                return;
            }
            if (day < next) return;
            galleryDay = day;
            SetInt(KEY_GALLERY_NEXT, day + every);
            manager.AddClient(StoreClientListGun.CreateULBuyer());
            Gsx.Log.Log("Patron gallery: an upper-level buyer comes today (next in " + every + " days).");
        }

        /// <summary>Night report lines for tomorrow (Patron.Announce).</summary>
        internal static void Night(int tomorrow)
        {
            PlayerStore ps = PlayerStore.Instance;
            if (ps == null) return;
            int next = GetInt(KEY_GALLERY_NEXT, -1);
            if (Closed > 0 && next >= 0 && next <= tomorrow) ps.AddNightLog(Gsx.L("patron_gallery_nightlog"), Gsx.NIGHTLOG_GOOD);
        }

        internal static string Status()
        {
            var sb = new StringBuilder("Patron gallery [" + GetStr(KEY_GALLERY) + "], next visitor day " + GetInt(KEY_GALLERY_NEXT, -1));
            return sb.ToString();
        }
    }
}
