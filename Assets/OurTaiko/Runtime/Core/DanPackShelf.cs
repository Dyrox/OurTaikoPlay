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
        /// shelf given the same one lists them again. None: this shelf's own.
        /// </param>
        public DanPackShelf(IEnumerable<DanPack> site, DanPack local, string moreTitle, Dictionary<string, List<DanCourseEntry>> byCode = null)
        {
            Packs = site.Concat(new[] { local }.Where(p => p != null && p.Courses.Count > 0)).ToList();
            this.byCode = byCode ?? new Dictionary<string, List<DanCourseEntry>>();
            var course = new DanCourse { Id = MoreId, Color = MoreColor };
            course.Titles[""] = moreTitle;
            more = new DanCourseEntry { Course = course, Path = MoreId, IsMore = true };
            Open(Default);
        }

        DanPack Default => Packs.FirstOrDefault(p => p.Formal) ?? Packs.FirstOrDefault();
        string Key => Current?.Id ?? "";

        /// <summary>The highest rank among the open pack's own courses (DanCourse.DanIndex); -1 when none names one.</summary>
        public int DanIndexMax => Current == null ? -1 : Current.Courses.Select(c => c.Course.DanIndex).DefaultIfEmpty(-1).Max();

        /// <summary>Puts a pack of Packs (null: none) on the ribbon.</summary>
        public void Open(DanPack pack)
        {
            Current = pack;
            courses.Clear();
            if (pack != null) courses.AddRange(pack.Courses);
            if (byCode.TryGetValue(Key, out var added)) foreach (var entry in added) Put(entry);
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
        /// A course a code fetched joins the open pack's ribbon before 「更多」, or replaces the listed
        /// one it is. Returns its index.
        /// </summary>
        public int Insert(DanCourseEntry entry)
        {
            if (!byCode.TryGetValue(Key, out var added)) byCode[Key] = added = new List<DanCourseEntry>();
            added.RemoveAll(c => Same(c, entry));
            added.Add(entry);
            courses.Remove(more);
            int index = Put(entry);
            courses.Add(more);
            return index;
        }

        int Put(DanCourseEntry entry)
        {
            int index = courses.FindIndex(c => Same(c, entry));
            if (index >= 0) { courses[index] = entry; return index; }
            courses.Add(entry);
            return courses.Count - 1;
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
