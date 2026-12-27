using System;
using System.Collections.Generic;
using System.Linq;

namespace OurTaiko
{
    /// <summary>
    /// One page of the 段位道場 select: ローカル (every local course) or a pack of the site (its
    /// courses, then the 外伝 entry that takes a course code).
    /// </summary>
    public sealed class DanSelectPage
    {
        public string Title;
        public bool IsLocal;
        public readonly List<DanCourseEntry> Courses = new List<DanCourseEntry>();

        public int GaidenIndex => Courses.FindIndex(c => c.IsGaiden);
    }

    /// <summary>Builds the pages of the 段位道場 select and places the 外伝 entry and the courses its codes fetch.</summary>
    public static class DanSelectPages
    {
        public const string GaidenId = "gaiden";
        /// <summary>box/folder 6: the green plaque.</summary>
        public const int GaidenColor = 6;

        /// <summary>The local page, then one a pack in the site's order, each ending with the 外伝 entry.</summary>
        /// <param name="local">The courses of the song library roots.</param>
        /// <param name="packs">DanCourseLoader.LoadPacks.</param>
        /// <param name="localTitle">The local page's title in the player's language (DanText.LocalPageTitle).</param>
        /// <param name="gaidenTitle">The 外伝 entry's title in the player's language (DanText.GaidenTitle).</param>
        public static List<DanSelectPage> Build(IEnumerable<DanCourseEntry> local, IEnumerable<DanPack> packs, string language, string localTitle, string gaidenTitle)
        {
            var pages = new List<DanSelectPage> { new DanSelectPage { Title = localTitle, IsLocal = true } };
            pages[0].Courses.AddRange(local);
            foreach (var pack in packs)
            {
                var page = new DanSelectPage { Title = pack.Title(language) };
                page.Courses.AddRange(pack.Courses);
                page.Courses.Add(Gaiden(gaidenTitle));
                pages.Add(page);
            }
            return pages;
        }

        /// <summary>The 外伝 entry of a pack's page: a course in name only.</summary>
        public static DanCourseEntry Gaiden(string title)
        {
            var course = new DanCourse { Id = GaidenId, IsLocal = false, Color = GaidenColor };
            course.Titles[""] = title;
            return new DanCourseEntry { Course = course, Path = GaidenId, IsGaiden = true };
        }

        /// <summary>
        /// A course a code fetched joins its page before the 外伝 entry, or replaces the listed one
        /// with its id. Returns its index.
        /// </summary>
        public static int Insert(DanSelectPage page, DanCourseEntry entry)
        {
            int existing = page.Courses.FindIndex(c => !c.IsGaiden && c.Course.Id == entry.Course.Id);
            if (existing >= 0) { page.Courses[existing] = entry; return existing; }
            int at = page.GaidenIndex;
            if (at < 0) at = page.Courses.Count;
            page.Courses.Insert(at, entry);
            return at;
        }

        /// <summary>A code as typed: six capital letters or digits, or null.</summary>
        public static string CleanCode(string typed)
        {
            string code = new string((typed ?? "").Where(char.IsLetterOrDigit).ToArray()).ToUpperInvariant();
            return code.Length == 6 && code.All(c => c < 128) ? code : null;
        }
    }
}
