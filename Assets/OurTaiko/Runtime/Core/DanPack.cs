using System.Collections.Generic;
using System.Linq;

namespace OurTaiko
{
    /// <summary>
    /// A 段位 pack: a set of courses shown together, which the 段位道場 select shows one of at a time.
    /// The site hands its packs out newest first (GET /api/v2/game/dans); the local courses (each
    /// library root's Dan/) are a pack of their own.
    /// </summary>
    public sealed class DanPack
    {
        /// <summary>The local courses' pack; the site's IDs are 32 hex digits.</summary>
        public const string LocalId = "local";

        public string Id = "";
        /// <summary>Passing a course of a formal pack earns the badge of the rank it stands for.</summary>
        public bool Formal;
        /// <summary>The names and descriptions by language code, as a course's Titles.</summary>
        public readonly Dictionary<string, string> Titles = new Dictionary<string, string>(), Descriptions = new Dictionary<string, string>();
        /// <summary>The courses in the pack's own order.</summary>
        public readonly List<DanCourseEntry> Courses = new List<DanCourseEntry>();

        public bool IsLocal => Id == LocalId;

        /// <summary>The name in `language`, else the English one, else any that is written, else the id.</summary>
        public string Title(string language) => Text(Titles, language) ?? Id;

        /// <summary>The description, chosen as the name is; empty when there is none.</summary>
        public string Description(string language) => Text(Descriptions, language) ?? "";

        static string Text(Dictionary<string, string> texts, string language)
        {
            if (language != null && texts.TryGetValue(language, out string t) && t.Length > 0) return t;
            if (texts.TryGetValue("en", out t) && t.Length > 0) return t;
            return texts.Values.FirstOrDefault(v => v.Length > 0);
        }
    }
}
