using System;
using Newtonsoft.Json.Linq;
using System.Collections.Generic;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using SQLite;

namespace OurTaiko
{
    /// <summary>
    /// Every 段位 attempt played for real (not under オート), one row each, in the same database as
    /// the song scores (YataiDON dan_scores). A row keeps what it was an attempt at in the open: the
    /// course's id, its songs and its content (each played block's hash and the exams' borders).
    /// Which rows are a course's record depends on the course (RowsOf): a formal one's are every
    /// attempt at its songs, since the site fixes it and only follows its charts as they are updated;
    /// any other's are those with the same content too, so changing a chart or a border starts a new
    /// record. Best() is the course's best verdict, score and number of songs reached.
    ///
    /// Until version 9 of the file a row had only a hash of all that and of the server's address
    /// (LegacyKey), which nothing can be read back from. Such a row keeps the hash until the course it
    /// was an attempt at is read again (Claim), and belongs to no record before that.
    /// </summary>
    public sealed class DanRecordStore
    {
        /// <summary>One attempt, a row of the DanRecords table.</summary>
        [UnityEngine.Scripting.Preserve, Table("DanRecords")]
        public sealed class Attempt
        {
            [PrimaryKey, AutoIncrement] public int id { get; set; }
            /// <summary>The course's id; null, as the three below, on a row nothing has claimed.</summary>
            [Indexed] public string danId { get; set; }
            /// <summary>A course of the player's own files, whose id is only theirs.</summary>
            public bool isLocal { get; set; }
            /// <summary>The songs in order (SongsKey) and what the course was then (ContentKey), as text.</summary>
            public string songs { get; set; }
            public string content { get; set; }
            /// <summary>The key of a row from before version 9 (LegacyKey) until it is claimed; null on every other.</summary>
            [Indexed] public string legacyKey { get; set; }
            public string title { get; set; }
            public int verdict { get; set; }
            public int score { get; set; }
            public int maxCombo { get; set; }
            public double gaugePoints { get; set; }
            public int arrival { get; set; }
            public long playedAt { get; set; }
            /// <summary>
            /// Since 2026-10-23: each played song's counts as JSON ([{good,ok,bad,rolls,score,combo}, …])
            /// and the course gauge percentage, for the 自己ベスト under each exam. Null on older rows.
            /// </summary>
            public string songStats { get; set; }
            public int gaugePercent { get; set; }
        }

        /// <summary>
        /// A course's best over all its attempts: the highest verdict, score and number of songs
        /// reached (Arrival), each taken on its own, and how many attempts there were.
        /// </summary>
        public readonly struct Best
        {
            public readonly int Verdict, Score, Arrival, Attempts;
            public Best(int verdict, int score, int arrival, int attempts) { Verdict = verdict; Score = score; Arrival = arrival; Attempts = attempts; }
        }

        static DanRecordStore shared;
        readonly GameDatabase database;
        public static DanRecordStore Shared
        {
            get => shared ??= new DanRecordStore(GameDatabase.DefaultPath);
            set => shared = value;
        }

        public DanRecordStore(string path) : this(new GameDatabase(path)) { }
        public DanRecordStore(GameDatabase database) => this.database = database;

        /// <summary>
        /// The course's songs, a line each: a site's song as source/id, a local one as its score key (the
        /// file's hash), then the course and side played.
        /// </summary>
        static string SongsKey(DanCourseEntry entry) => string.Join("\n", entry.Songs.Select(song =>
            (entry.Course.IsLocal ? song.Song.ScoreKey : song.Ref.Source + "/" + song.Ref.Id) + "/" + SongInfo.CourseName(song.Ref.Difficulty) + "/" + song.Side));

        /// <summary>
        /// What the course is besides its songs: each played block's content hash (a site's song keeps
        /// its id as its chart is replaced; empty for a local one, whose score key changes with the
        /// file), then the exams' borders.
        /// </summary>
        static string ContentKey(DanCourseEntry entry)
        {
            var text = new StringBuilder();
            foreach (var song in entry.Songs) text.Append(song.ChartHash).Append('\n');
            AppendExams(text, entry.Course);
            return text.ToString();
        }

        /// <summary>The exams, a line each. Rows hold it, and LegacyKey hashes it: its form never changes.</summary>
        static void AppendExams(StringBuilder text, DanCourse course)
        {
            foreach (var exam in course.Exams)
            {
                text.Append(exam.Type).Append(',').Append(exam.Range).Append(',').Append(exam.Course.Red).Append(',').Append(exam.Course.Gold);
                if (exam.PerSong) foreach (var border in exam.Songs) text.Append(';').Append(border is DanBorder b ? b.Red + "/" + b.Gold : "-");
                text.Append('\n');
            }
        }

        /// <summary>
        /// The key versions before 9 stored a course's attempts under: the SHA-256 (lower-case hex) of
        /// its id, its server, each song's score key, course and block hash, and its exams' borders.
        /// Never changes: the rows left by those versions are found by it.
        /// </summary>
        /// <param name="server">The address of the server that handed the course out; empty for a local one.</param>
        static string LegacyKey(DanCourseEntry entry, string server)
        {
            var text = new StringBuilder();
            text.Append(entry.Course.Id).Append('\n').Append(server).Append('\n');
            foreach (var song in entry.Songs)
                text.Append(song.Song.ScoreKey).Append('/').Append(SongInfo.CourseName(song.Ref.Difficulty)).Append('/').Append(song.ChartHash).Append('\n');
            AppendExams(text, entry.Course);
            using var sha = SHA256.Create();
            return BitConverter.ToString(sha.ComputeHash(Encoding.UTF8.GetBytes(text.ToString()))).Replace("-", "").ToLowerInvariant();
        }

        /// <summary>
        /// Gives the attempts older versions recorded to the courses they were at: those of `entries`
        /// whose old key a row still has. Called with every course as it is read, played or not: the
        /// old key follows the charts' hashes, so once a chart is replaced its rows are found no more.
        /// Costs one query when nothing is left to claim, whatever is read.
        /// </summary>
        /// <param name="serverOf">
        /// The address a source was a server of its own at (ServerConfig.AddressOf), which its courses'
        /// old keys have; null for a source that never was one. A course then had one server, so one
        /// of songs of two sources has no old rows.
        /// </param>
        public void Claim(IEnumerable<DanCourseEntry> entries, Func<string, string> serverOf)
        {
            using var db = database.Open();
            var waiting = new HashSet<string>(db.QueryScalars<string>("SELECT DISTINCT legacyKey FROM DanRecords WHERE legacyKey IS NOT NULL"));
            if (waiting.Count == 0) return;
            var found = new List<(string Key, DanCourseEntry Entry)>();
            foreach (var entry in entries)
            {
                if (!entry.IsPlayable || entry.Songs.Count == 0) continue;
                string source = entry.Songs[0].Ref.Source;
                if (entry.Songs.Any(s => s.Ref.Source != source)) continue;
                string server = entry.Course.IsLocal ? "" : serverOf(source);
                if (server == null) continue;
                string key = LegacyKey(entry, server);
                if (waiting.Remove(key)) found.Add((key, entry));
            }
            if (found.Count == 0) return;
            db.RunInTransaction(() =>
            {
                foreach (var (key, entry) in found)
                    db.Execute("UPDATE DanRecords SET danId = ?, isLocal = ?, songs = ?, content = ?, legacyKey = NULL WHERE legacyKey = ?",
                        entry.Course.Id, entry.Course.IsLocal, SongsKey(entry), ContentKey(entry), key);
            });
        }

        /// <summary>The attempts that are the course's record; none for a course that cannot be played.</summary>
        static List<Attempt> RowsOf(SQLiteConnection db, DanCourseEntry entry)
        {
            if (!entry.IsPlayable) return new List<Attempt>();
            string id = entry.Course.Id, songs = SongsKey(entry);
            bool local = entry.Course.IsLocal;
            var rows = db.Table<Attempt>().Where(a => a.danId == id && a.isLocal == local && a.songs == songs).ToList();
            if (entry.Course.Formal) return rows;
            string content = ContentKey(entry);
            return rows.FindAll(a => a.content == content);
        }

        static Best? BestOf(List<Attempt> rows) => rows.Count == 0 ? null
            : new Best(rows.Max(a => a.verdict), rows.Max(a => a.score), rows.Max(a => a.arrival), rows.Count);

        /// <summary>The course's best so far, or null when it has no attempt.</summary>
        public Best? Get(DanCourseEntry entry)
        {
            using var db = database.Open();
            return BestOf(RowsOf(db, entry));
        }

        /// <summary>Adds an attempt at the course; returns its best before it (null for a first attempt).</summary>
        /// <param name="title">The course's name as the player saw it, for reading the file by hand.</param>
        /// <param name="songs">The played songs' counts in order.</param>
        /// <param name="gaugePercent">The course's gauge percentage at the end.</param>
        public Best? Save(DanCourseEntry entry, string title, int verdict, int score, int maxCombo, double gaugePoints, int arrival,
            IReadOnlyList<DanSongStats> songs = null, int gaugePercent = 0)
        {
            using var db = database.Open();
            var before = BestOf(RowsOf(db, entry));
            db.Insert(new Attempt
            {
                danId = entry.Course.Id, isLocal = entry.Course.IsLocal, songs = SongsKey(entry), content = ContentKey(entry),
                title = title, verdict = verdict, score = score, maxCombo = maxCombo,
                gaugePoints = gaugePoints, arrival = arrival, playedAt = DateTimeOffset.UtcNow.ToUnixTimeSeconds(),
                songStats = songs == null ? null : StatsJson(songs), gaugePercent = gaugePercent,
            });
            return before;
        }

        static string StatsJson(IReadOnlyList<DanSongStats> songs)
        {
            var list = new JArray();
            foreach (var s in songs)
                list.Add(new JObject { ["good"] = s.Good, ["ok"] = s.Ok, ["bad"] = s.Bad, ["rolls"] = s.Rolls, ["score"] = s.Score, ["combo"] = s.MaxCombo,
                    ["adlib"] = new JArray(s.AdLibGood, s.AdLibOk), ["mines"] = s.Mines });
            return list.ToString(Newtonsoft.Json.Formatting.None);
        }

        /// <summary>The songs' counts a row holds as JSON (StatsJson); none when it is empty or does not parse.</summary>
        static List<DanSongStats> StatsOf(string json)
        {
            var songs = new List<DanSongStats>();
            if (string.IsNullOrEmpty(json)) return songs;
            try
            {
                foreach (var item in JArray.Parse(json))
                    songs.Add(new DanSongStats
                    {
                        Good = item.Value<int?>("good") ?? 0, Ok = item.Value<int?>("ok") ?? 0, Bad = item.Value<int?>("bad") ?? 0,
                        Rolls = item.Value<int?>("rolls") ?? 0, Score = item.Value<int?>("score") ?? 0, MaxCombo = item.Value<int?>("combo") ?? 0,
                        // Records from before these were kept read 0.
                        AdLibGood = item["adlib"] is JArray a && a.Count == 2 ? a[0].Value<int>() : 0,
                        AdLibOk = item["adlib"] is JArray b && b.Count == 2 ? b[1].Value<int>() : 0,
                        Mines = item.Value<int?>("mines") ?? 0,
                    });
            }
            catch (Newtonsoft.Json.JsonException) { songs.Clear(); }
            return songs;
        }

        /// <summary>
        /// The 自己ベスト of each exam, as the arcade's select screen shows under each condition: one
        /// value per song for per-song exams, else one for the course; null where no attempt counted
        /// it (the song never reached, or only attempts from before the counts were kept). "Less"
        /// exams keep the lowest, the others the highest; the gauge is the course's percentage.
        /// </summary>
        public int?[][] ExamBests(DanCourseEntry entry)
        {
            var course = entry.Course;
            var bests = new int?[course.Exams.Count][];
            for (int i = 0; i < bests.Length; i++) bests[i] = new int?[course.Exams[i].PerSong ? course.Songs.Count : 1];
            using var db = database.Open();
            foreach (var row in RowsOf(db, entry))
            {
                if (row.songStats == null) continue;
                var songs = StatsOf(row.songStats);
                for (int i = 0; i < bests.Length; i++)
                {
                    var exam = course.Exams[i];
                    for (int k = 0; k < bests[i].Length; k++)
                    {
                        int? value = ExamValue(exam, songs, row.gaugePercent, exam.PerSong ? k : -1);
                        if (value == null) continue;
                        var best = bests[i][k];
                        bests[i][k] = best == null ? value : exam.Range == DanExamRange.Less ? Math.Min(best.Value, value.Value) : Math.Max(best.Value, value.Value);
                    }
                }
            }
            return bests;
        }

        /// <summary>
        /// What an exam counted in one attempt: over the course (song -1, the songs played) or over
        /// one song (null when that song was not reached).
        /// </summary>
        static int? ExamValue(DanExam exam, List<DanSongStats> songs, int gaugePercent, int song)
        {
            if (exam.Type == DanExamType.Gauge) return gaugePercent;
            if (song >= songs.Count) return null;
            var s = song < 0 ? songs.Aggregate(default(DanSongStats), (sum, x) => sum + x) : songs[song];
            switch (exam.Type)
            {
                case DanExamType.Good: return s.Good;
                case DanExamType.Ok: return s.Ok;
                case DanExamType.Bad: return s.Bad;
                case DanExamType.Hits: return s.Good + s.Ok + s.Rolls;
                case DanExamType.Score: return s.Score;
                case DanExamType.Combo: return s.MaxCombo;
                case DanExamType.Rolls: return s.Rolls;
                default: return null;
            }
        }
    }
}
