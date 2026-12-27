using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Newtonsoft.Json.Linq;

namespace OurTaiko
{
    /// <summary>
    /// Reads the courses: the site's packs (OnlineClient.DanPacks) and single courses asked for by
    /// their code, and the local course files (each song library root's Dan/*.otdan.json). The
    /// attempts recorded before records were kept by the course's id are claimed for each course as it
    /// is read (DanRecordStore.Claim).
    /// </summary>
    public static class DanCourseLoader
    {
        public const string LocalFolder = "Dan", LocalPattern = "*.otdan.json";
        /// <summary>The site's route of its packs; a course's code follows it.</summary>
        const string SiteRoute = "/api/v2/game/dans";

        /// <summary>
        /// Every root's Dan/*.otdan.json (subfolders too), in ordinal path order. A file that cannot
        /// be read or parsed becomes an entry that carries the error.
        /// </summary>
        public static List<DanCourseEntry> LoadLocal(IEnumerable<string> roots, DanCourseResolver resolver)
        {
            var entries = new List<DanCourseEntry>();
            foreach (string root in roots)
            {
                string folder = Path.Combine(root, LocalFolder);
                if (!Directory.Exists(folder)) continue;
                foreach (string file in Directory.EnumerateFiles(folder, LocalPattern, SearchOption.AllDirectories).OrderBy(f => f, StringComparer.Ordinal))
                {
                    DanCourse course;
                    try { course = DanCourse.Parse(ReadText(file)); }
                    catch (Exception error) when (error is FormatException || error is IOException || error is UnauthorizedAccessException)
                    { entries.Add(Broken(file, error.Message)); continue; }
                    entries.Add(resolver.Resolve(course, file));
                }
            }
            Claim(entries);
            return entries;
        }

        /// <summary>
        /// The site's packs in its order, each with its courses in the pack's own. A pack that cannot
        /// be read is logged and left out; a course that cannot be becomes an entry that carries the
        /// error. A course in two packs is two entries.
        /// </summary>
        /// <param name="packs">OnlineClient.DanPacks; null (none read yet) gives no packs.</param>
        public static List<DanPack> LoadPacks(JArray packs, DanCourseResolver resolver)
        {
            var list = new List<DanPack>();
            foreach (var item in packs ?? new JArray())
            {
                try { list.Add(ReadPack(item, resolver)); }
                catch (FormatException error) { Log.Warn("Dan", "段位 pack left out: " + error.Message); }
            }
            Claim(list.SelectMany(p => p.Courses));
            return list;
        }

        /// <summary>
        /// The course the site gave for a code (OnlineClient.DanByCodeAsync). One that cannot be read is
        /// a FormatException: there is no list for it to be shown greyed out in.
        /// </summary>
        public static DanCourseEntry LoadCode(JObject course, string code, DanCourseResolver resolver) => ReadFetched(course, SiteRoute + "/" + code, resolver);

        /// <summary>A course LoadCode gave, read again from the same answer: its songs are looked for anew.</summary>
        public static DanCourseEntry Reread(DanCourseEntry entry, DanCourseResolver resolver) => ReadFetched(entry.Fetched, entry.Path, resolver);

        static DanCourseEntry ReadFetched(JObject course, string path, DanCourseResolver resolver)
        {
            var entry = resolver.Resolve(DanCourse.From(course, isLocal: false), path);
            entry.Fetched = course;
            Claim(new[] { entry });
            return entry;
        }

        static DanPack ReadPack(JToken item, DanCourseResolver resolver)
        {
            if (!(item is JObject root) || root["id"]?.Type != JTokenType.String || ((string)root["id"]).Length == 0)
                throw new FormatException("A pack needs an id.");
            var pack = new DanPack { Id = (string)root["id"], Formal = root["formal"]?.Type == JTokenType.Boolean && (bool)root["formal"] };
            if (!(root["dans"] is JArray dans)) throw new FormatException($"Pack {pack.Id} has no courses.");
            ReadTexts(root["title"], pack.Titles);
            ReadTexts(root["description"], pack.Descriptions);
            foreach (var course in dans)
            {
                try { pack.Courses.Add(resolver.Resolve(DanCourse.From(course as JObject ?? throw new FormatException("A course must be an object."), isLocal: false), SiteRoute)); }
                catch (FormatException error) { pack.Courses.Add(BrokenOf(course as JObject, error.Message)); }
            }
            return pack;
        }

        /// <summary>An entry for a course of the site that could not be read: with what names it has, and the error.</summary>
        static DanCourseEntry BrokenOf(JObject value, string error)
        {
            var course = new DanCourse { IsLocal = false, Id = value?["id"]?.Type == JTokenType.String ? (string)value["id"] : "?" };
            ReadTexts(value?["title"], course.Titles);
            return new DanCourseEntry { Course = course, Path = SiteRoute, Error = error };
        }

        /// <summary>The texts by language of {"ja": …}; what is not a text is left out.</summary>
        static void ReadTexts(JToken value, Dictionary<string, string> texts)
        {
            if (!(value is JObject languages)) return;
            foreach (var p in languages.Properties())
                if (p.Value.Type == JTokenType.String) texts[p.Name] = (string)p.Value;
        }

        static void Claim(IEnumerable<DanCourseEntry> entries) => DanRecordStore.Shared.Claim(entries, Online.ServerConfig.AddressOf);

        static string ReadText(string file) => LocalSongScanner.ReadText(File.ReadAllBytes(file));

        /// <summary>An entry for a file that could not be read: named after it, with the error.</summary>
        static DanCourseEntry Broken(string file, string error)
        {
            string name = Path.GetFileName(file);
            var course = new DanCourse { Id = name };
            course.Titles[""] = name.EndsWith(".otdan.json") ? name.Substring(0, name.Length - ".otdan.json".Length) : Path.GetFileNameWithoutExtension(name);
            return new DanCourseEntry { Course = course, Path = file, Error = error };
        }
    }
}
