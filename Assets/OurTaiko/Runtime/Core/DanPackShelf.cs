using System;
using System.Collections.Generic;
using System.Linq;

namespace OurTaiko
{
    /// <summary>
    /// What the 段位道場 select shows: the packs there are, the open one, and the ribbon's courses,
    /// which are the open pack's in its own order, those a course code fetched while it was open,
    /// and 「更多」 (DanCourseEntry.IsMore), where another pack is chosen.
    /// </summary>
    public sealed class DanPackShelf
    {
        public const string MoreId = "more";
        /// <summary>box/folder 6: the green plaque.</summary>
        public const int MoreColor = 6;

        /// <summary>What a course fetched while there was no pack is kept under.</summary>
        const string NoPack = "";

        readonly Dictionary<string, List<DanCourseEntry>> byCode;
        readonly DanCourseEntry more;
        readonly List<DanCourseEntry> courses = new List<DanCourseEntry>();

        /// <summary>The site's packs in the site's order (newest first), then the local one.</summary>
        public IReadOnlyList<DanPack> Packs { get; }
        /// <summary>The pack on the ribbon; null when there is none.</summary>
        public DanPack Current { get; private set; }
        /// <summary>The ribbon, never empty: 「更多」 is always its last.</summary>
        public IReadOnlyList<DanCourseEntry> Courses => courses;

        /// <summary>
        /// Opens on the newest formal pack, else the first there is: the local one when the site has none.
        /// </summary>
        /// <param name="site">The site's packs, in its order.</param>
        /// <param name="local">The local courses; without a course it is no pack.</param>
        /// <param name="moreTitle">「更多」 in the player's language (DanText.MoreTitle).</param>
        /// <param name="byCode">
        /// The courses fetched by code, by the pack they were added to; Insert adds to it, so a later
        /// shelf given the same one lists them again. Those fetched before there was any pack go to the
        /// one that opens. None: this shelf's own.
        /// </param>
        /// <param name="reread">
        /// Reads a course of byCode again, as the packs have been: its songs may have come, gone or
        /// changed since (DanCourseLoader.Reread). None: as it was read first.
        /// </param>
        public DanPackShelf(IEnumerable<DanPack> site, DanPack local, string moreTitle, Dictionary<string, List<DanCourseEntry>> byCode = null,
            Func<DanCourseEntry, DanCourseEntry> reread = null)
        {
            Packs = site.Concat(new[] { local }.Where(p => p != null && p.Courses.Count > 0)).ToList();
            this.byCode = byCode ?? new Dictionary<string, List<DanCourseEntry>>();
            if (reread != null)
                foreach (var added in this.byCode.Values)
                    for (int i = 0; i < added.Count; i++) added[i] = reread(added[i]);
            if (Default != null && this.byCode.Remove(NoPack, out var early))
                foreach (var entry in early) Keep(Default.Id, entry);
            var course = new DanCourse { Id = MoreId, Color = MoreColor };
            course.Titles[""] = moreTitle;
            more = new DanCourseEntry { Course = course, Path = MoreId, IsMore = true };
            Open(Default);
        }

        DanPack Default => Packs.FirstOrDefault(p => p.Formal) ?? Packs.FirstOrDefault();
        string Key => Current?.Id ?? NoPack;

        /// <summary>The highest rank among the open pack's own courses (DanCourse.DanIndex); -1 when none names one.</summary>
        public int DanIndexMax => Current == null ? -1 : Current.Courses.Select(c => c.Course.DanIndex).DefaultIfEmpty(-1).Max();

        /// <summary>
        /// Puts a pack of Packs (null: none) on the ribbon. A course fetched by its code is shown as the
        /// packs list it when one does, this pack or another: they are read again, its answer is not.
        /// </summary>
        public void Open(DanPack pack)
        {
            Current = pack;
            courses.Clear();
            if (pack != null) courses.AddRange(pack.Courses);
            if (byCode.TryGetValue(Key, out var added)) courses.AddRange(added.Where(c => !courses.Exists(x => Same(x, c))).Select(c => Listed(c) ?? c).ToList());
            courses.Add(more);
        }

        /// <summary>
        /// Opens the pack with that id on one of its courses, as they were left: a course can be in
        /// several packs. When that pack is gone, or no longer has the course, the first one that has
        /// it is opened, and failing that the pack alone. Returns the course's index on the ribbon, 0
        /// when it is on none.
        /// </summary>
        public int Return(string packId, DanCourseEntry course)
        {
            var left = Packs.FirstOrDefault(p => p.Id == packId);
            foreach (var pack in new[] { left ?? Default }.Concat(Packs))
            {
                Open(pack);
                int index = courses.FindIndex(c => Same(c, course));
                if (index >= 0) return index;
            }
            Open(left ?? Default);
            return 0;
        }

        /// <summary>
        /// A course a code has just fetched joins the open pack's ribbon before 「更多」, unless the pack lists
        /// it. In every pack that does, it takes the listed one's place, being the later of the two until
        /// the packs are read again. Returns its index.
        /// </summary>
        public int Insert(DanCourseEntry entry)
        {
            foreach (var pack in Packs)
            {
                int listed = pack.Courses.FindIndex(c => Same(c, entry));
                if (listed >= 0) pack.Courses[listed] = entry;
            }
            if (Current == null || !Current.Courses.Contains(entry)) Keep(Key, entry);
            Open(Current);
            return courses.IndexOf(entry);
        }

        /// <summary>The course as a pack lists it; null when none does.</summary>
        DanCourseEntry Listed(DanCourseEntry entry) => Packs.SelectMany(p => p.Courses).FirstOrDefault(c => Same(c, entry));

        /// <summary>Keeps a fetched course with a pack, in place of what was fetched of it before.</summary>
        void Keep(string pack, DanCourseEntry entry)
        {
            if (!byCode.TryGetValue(pack, out var added)) byCode[pack] = added = new List<DanCourseEntry>();
            added.RemoveAll(c => Same(c, entry));
            added.Add(entry);
        }

        /// <summary>
        /// Whether two entries are one course. The site's ids are its own; a local course's is whatever
        /// its file says, so two files can claim one id.
        /// </summary>
        static bool Same(DanCourseEntry a, DanCourseEntry b) =>
            a.Course.Id == b.Course.Id && a.Course.IsLocal == b.Course.IsLocal && (!a.Course.IsLocal || a.Path == b.Path);

        /// <summary>A code as typed: six capital letters or digits, or null.</summary>
        public static string CleanCode(string typed)
        {
            string code = new string((typed ?? "").Where(char.IsLetterOrDigit).ToArray()).ToUpperInvariant();
            return code.Length == 6 && code.All(c => c < 128) ? code : null;
        }
    }
}
