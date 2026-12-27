using System;
using System.IO;
using System.Linq;
using NUnit.Framework;
using OurTaiko.Online;
using UnityEngine;

namespace OurTaiko.Tests
{
    public sealed class DanResultLogicTests
    {
        [Test]
        public void HitsShowThePlatesTurnThePageLandItAndLeave()
        {
            var flow = new DanResultFlow(3, 0);
            Assert.That(flow.Hit(100), Is.False, "Input lock.");
            Assert.That(flow.Hit(600), Is.True);
            Assert.That(flow.State, Is.EqualTo(DanResultFlow.Phase.Songs), "The first hit lands every plate.");
            Assert.That(flow.SongsTime(600), Is.GreaterThanOrEqualTo(DanResultFlow.LandMs(2) + DanResultFlow.SlideMs));
            Assert.That(flow.Hit(700), Is.False, "Each change locks the drum for 500 ms.");
            flow.Hit(1100);
            Assert.That(flow.State, Is.EqualTo(DanResultFlow.Phase.Totals));
            Assert.That(flow.StampShown(1200), Is.False);
            double stamp = 1100 + flow.StampAt;
            Assert.That(flow.StampShown(stamp), Is.True, "The stamp lands on its own.");
            Assert.That(flow.Hit(stamp + 100), Is.False, "The stamp stays up 500 ms.");
            flow.Hit(stamp + 600);
            Assert.That(flow.State, Is.EqualTo(DanResultFlow.Phase.Left));

            var quick = new DanResultFlow(1, 0);
            quick.Hit(5000); quick.Hit(5600);
            Assert.That(quick.Skipped, Is.True, "A hit before the stamp lands everything.");
            Assert.That(quick.StampShown(5600 + DanResultFlow.WaitMs), Is.True, "The stamp follows 500 ms on.");
            Assert.That(quick.Hit(5600 + DanResultFlow.WaitMs + 100), Is.False);
        }

        [Test]
        public void RecordsKeepEveryAttemptAndAChangedCourseIsAnother()
        {
            string path = Path.Combine(Path.GetTempPath(), "dan-records-" + Guid.NewGuid().ToString("N") + ".sqlite3");
            var song = ScriptableObject.CreateInstance<SongDefinition>();
            var chart = new TextAsset("TITLE:x\nBPM:120\nCOURSE:Oni\nLEVEL:5\n#START\n1,\n#END");
            try
            {
                song.name = "x"; song.localChartSha256 = "abc"; song.chart = chart;
                DanCourseEntry Entry(string exams) => new DanCourseResolver(new[] { song }, null).Resolve(DanCourse.Parse(
                    "{\"id\":\"local:r\",\"title\":\"x\",\"songs\":[{\"chart\":{\"sha256\":\"abc\"}}],\"exams\":" + exams + "}"));
                Assert.That(Entry("[]").IsPlayable, Is.True);
                var store = new DanRecordStore(path);
                var full = Entry("[{\"type\":\"gauge\",\"range\":\"more\",\"value\":[100]}]");
                Assert.That(store.Get(full), Is.Null);
                Assert.That(store.Save(full, "x", 1, 900000, 300, 10000, 3), Is.Null, "No best before the first attempt.");
                var before = store.Save(full, "x", 0, 950000, 200, 5000, 1);
                Assert.That(before?.Verdict, Is.EqualTo(1));
                var best = new DanRecordStore(path).Get(full).Value;
                Assert.That((best.Verdict, best.Score, best.Arrival, best.Attempts), Is.EqualTo((1, 950000, 3, 2)));
                Assert.That(store.Get(Entry("[{\"type\":\"gauge\",\"range\":\"more\",\"value\":[90]}]")), Is.Null, "Other borders are another course.");
                // The bests under each exam: the gauge's percentage, per-song counts where the song
                // was reached (less keeps the lowest), course-wide counts over the songs played; rows
                // from before the counts were kept do not count.
                var course = new DanCourseResolver(new[] { song }, null).Resolve(DanCourse.Parse("{\"id\":\"local:b\",\"title\":\"b\",\"songs\":[{\"chart\":{\"sha256\":\"abc\"}},{\"chart\":{\"sha256\":\"abc\"}}],"
                    + "\"exams\":[{\"type\":\"gauge\",\"range\":\"more\",\"value\":[100]},{\"type\":\"ok\",\"range\":\"less\",\"value\":[[10],[10]]},{\"type\":\"combo\",\"range\":\"more\",\"value\":[50]}]}"));
                store.Save(course, "b", 0, 1, 1, 0, 0);
                var bests = store.ExamBests(course);
                Assert.That(bests.Select(b => b.All(v => v == null)), Is.All.True, "nothing counted yet");
                store.Save(course, "b", 1, 1, 1, 9900, 2, new[] { new DanSongStats { Ok = 7, MaxCombo = 40 }, new DanSongStats { Ok = 3, MaxCombo = 44 } }, 99);
                store.Save(course, "b", 0, 1, 1, 5000, 1, new[] { new DanSongStats { Ok = 2, MaxCombo = 60 } }, 50);
                bests = store.ExamBests(course);
                Assert.That(bests[0], Is.EqualTo(new int?[] { 99 }));
                Assert.That(bests[1], Is.EqualTo(new int?[] { 2, 3 }));
                Assert.That(bests[2], Is.EqualTo(new int?[] { 60 }));
                song.localChartSha256 = "def";
                // The same song file edited: the course now finds it by its title (x) under the new hash.
                Assert.That(store.Get(new DanCourseResolver(new[] { song }, null).Resolve(DanCourse.Parse(
                    "{\"id\":\"local:r\",\"title\":\"x\",\"songs\":[{\"chart\":{\"sha256\":\"abc\"},\"title\":\"x\"}],\"exams\":[{\"type\":\"gauge\",\"range\":\"more\",\"value\":[100]}]}"))),
                    Is.Null, "Another chart is another course.");
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(song);
                UnityEngine.Object.DestroyImmediate(chart);
                if (File.Exists(path)) File.Delete(path);
            }
        }

        /// <summary>
        /// A site's course as the game reads it, with real values (OurTaiko Database's 2026超人 of
        /// December 2026): the songs are named, and so keyed, as OnlineManager does.
        /// </summary>
        sealed class SiteCourse : IDisposable
        {
            public const string Id = "1c1e908f7e6073ff61dd2ac55b7ab31f";
            /// <summary>
            /// What the game before version 9 stored its attempts under, worked out apart from this code
            /// (sha256 of the text DanRecordStore.LegacyKey describes).
            /// </summary>
            public const string LegacyKey = "77d579fcb13bcb33e7abbecce87130e8ef1c2225bc35b5909b9003eea1db787b";
            static readonly (string Id, string Course, string Hash)[] Charts =
            {
                ("e3ef6d54f29543d9bc869a3fe282d122", "Edit", "v2:15652f0a1478ef131e29c849674f31d88a26e52eadf686ea72723bbf6e6a062b"),
                ("df767638d29646d59998f7513508cbd1", "Oni", "v2:9c30d63e1761695cae121938c93ce37d14b1209e3a9790ee4f0b11eeacb65e6b"),
                ("346cd964ca0d481da4976cb46fc1c7c1", "Edit", "v2:868697ed64c02cd1d5d22de415da4fb1fa05fa5557b888d77ef7a9baa298ed8b"),
            };
            readonly System.Collections.Generic.Dictionary<string, SongDefinition> songs = new System.Collections.Generic.Dictionary<string, SongDefinition>();

            public SiteCourse()
            {
                string server = new OnlineEndpoint(new ServerConfig { baseUrl = ServerConfig.AddressOf("official") }).Id;
                foreach (var chart in Charts)
                {
                    var online = new OnlineChart { Server = server, Id = chart.Id };
                    online.Blocks.Add(new OnlineDifficulty { Course = chart.Course, Side = "single", Level = 10, ChartHash = chart.Hash });
                    var song = ScriptableObject.CreateInstance<SongDefinition>();
                    song.name = OnlineManager.SongKey(online); song.onlineChart = online;
                    songs[chart.Id] = song;
                }
            }

            /// <summary>The first song's chart replaced by its author.</summary>
            public void ReplaceChart() => songs[Charts[0].Id].onlineChart.Blocks[0].ChartHash = "v2:" + new string('0', 64);

            public DanCourseEntry Read(bool formal = true, int ok = 15) => new DanCourseResolver(null, (source, id) => source == "official" ? songs[id] : null)
                .Resolve(DanCourse.Parse("{\"format\":1,\"id\":\"" + Id + "\",\"title\":{\"ja\":\"2026超人\"},\"formal\":" + (formal ? "true" : "false") + ",\"songs\":["
                    + string.Join(",", Charts.Select(c => "{\"chart\":{\"source\":\"official\",\"id\":\"" + c.Id + "\",\"course\":\"" + c.Course + "\",\"side\":\"single\"}}"))
                    + "],\"exams\":[{\"type\":\"gauge\",\"range\":\"more\",\"value\":[100,100]},{\"type\":\"ok\",\"range\":\"less\",\"value\":[" + ok + ",6]},"
                    + "{\"type\":\"bad\",\"range\":\"less\",\"value\":[4,2]},{\"type\":\"rolls\",\"range\":\"more\",\"value\":[[49,50],[35,44],[34,42]]}]}", isLocal: false));

            public void Dispose() { foreach (var song in songs.Values) UnityEngine.Object.DestroyImmediate(song); }
        }

        /// <summary>A store whose file has one attempt of an older version for each key.</summary>
        static DanRecordStore StoreWithOldRows(string path, params string[] keys)
        {
            var database = new GameDatabase(path);
            using (var db = database.Open())
                foreach (string key in keys)
                    db.Execute("INSERT INTO DanRecords (isLocal, legacyKey, title, verdict, score, maxCombo, gaugePoints, arrival, playedAt, gaugePercent) VALUES (0, ?, '2026超人', 1, 900000, 300, 10000, 3, 1766000000, 100)", key);
            return new DanRecordStore(database);
        }

        /// <summary>
        /// The attempts of the game before version 9 are found by the key it hashed, and are the
        /// course's own from then on.
        /// </summary>
        [Test]
        public void OldAttemptsAreClaimedByTheirCourse()
        {
            string path = Path.Combine(Path.GetTempPath(), "dan-records-" + Guid.NewGuid().ToString("N") + ".sqlite3");
            // A local course's key: "local:r\n\nabc/Oni/\nGauge,More,100,100\n".
            const string localKey = "4564b48e063216edc86b8ab5dd9e751a1e1aed84796d664c49e51f24cab92a11";
            var song = ScriptableObject.CreateInstance<SongDefinition>();
            var chart = new TextAsset("TITLE:x\nBPM:120\nCOURSE:Oni\nLEVEL:5\n#START\n1,\n#END");
            using var course = new SiteCourse();
            try
            {
                song.name = "x"; song.localChartSha256 = "abc"; song.chart = chart;
                var local = new DanCourseResolver(new[] { song }, null).Resolve(DanCourse.Parse(
                    "{\"id\":\"local:r\",\"title\":\"x\",\"songs\":[{\"chart\":{\"sha256\":\"abc\"}}],\"exams\":[{\"type\":\"gauge\",\"range\":\"more\",\"value\":[100]}]}"));
                var store = StoreWithOldRows(path, SiteCourse.LegacyKey, SiteCourse.LegacyKey, localKey, "of a course that is gone");
                Assert.That(course.Read().IsPlayable, Is.True, course.Read().Error);
                Assert.That(store.Get(course.Read()), Is.Null, "Nothing has claimed them yet.");

                store.Claim(new[] { course.Read(), course.Read(), local }, ServerConfig.AddressOf);
                Assert.That((store.Get(course.Read())?.Score, store.Get(course.Read())?.Attempts), Is.EqualTo(((int?)900000, (int?)2)));
                Assert.That(store.Get(local)?.Attempts, Is.EqualTo(1));
                using (var db = new GameDatabase(path).Open())
                    Assert.That(db.QueryScalars<string>("SELECT legacyKey FROM DanRecords WHERE legacyKey IS NOT NULL"), Is.EqualTo(new[] { "of a course that is gone" }), "What no course claims stays.");
                Assert.That(store.Save(course.Read(), "2026超人", 4, 950000, 400, 10000, 3)?.Verdict, Is.EqualTo(1), "A new attempt joins them.");
                Assert.That(store.Get(course.Read())?.Attempts, Is.EqualTo(3));
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(song);
                UnityEngine.Object.DestroyImmediate(chart);
                if (File.Exists(path)) File.Delete(path);
            }
        }

        /// <summary>A formal course's record goes on as its charts and borders are updated; any other's starts anew.</summary>
        [Test]
        public void AFormalCoursesRecordOutlivesItsChartsAndBorders()
        {
            string path = Path.Combine(Path.GetTempPath(), "dan-records-" + Guid.NewGuid().ToString("N") + ".sqlite3");
            using var course = new SiteCourse();
            try
            {
                var store = new DanRecordStore(path);
                store.Save(course.Read(formal: false), "2026超人", 1, 900000, 300, 10000, 3);
                Assert.That(store.Get(course.Read(formal: true))?.Attempts, Is.EqualTo(1), "What was played before it joined a formal pack counts.");
                Assert.That(store.Get(course.Read(formal: false, ok: 20)), Is.Null);
                Assert.That(store.Get(course.Read(formal: true, ok: 20))?.Attempts, Is.EqualTo(1));
                course.ReplaceChart();
                Assert.That(store.Get(course.Read(formal: false)), Is.Null);
                Assert.That(store.Get(course.Read(formal: true))?.Attempts, Is.EqualTo(1));
            }
            finally { if (File.Exists(path)) File.Delete(path); }
        }
    }
}
