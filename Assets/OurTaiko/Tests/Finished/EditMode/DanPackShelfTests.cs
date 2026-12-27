using System.Collections.Generic;
using System.Linq;
using Newtonsoft.Json.Linq;
using NUnit.Framework;

namespace OurTaiko.Tests
{
    public sealed class DanPackShelfTests
    {
        static DanCourseEntry Course(string id, int rank = -1, string path = null)
        {
            var course = new DanCourse { Id = id, IsLocal = path != null };
            if (rank >= 0) course.Rewards = new JObject { ["dan"] = rank };
            return new DanCourseEntry { Course = course, Path = path ?? "/api/v2/game/dans" };
        }

        static DanPack Pack(string id, bool formal, params DanCourseEntry[] courses)
        {
            var pack = new DanPack { Id = id, Formal = formal };
            pack.Courses.AddRange(courses);
            return pack;
        }

        static DanPack Local(params DanCourseEntry[] courses) => Pack(DanPack.LocalId, false, courses);

        static string[] Ids(DanPackShelf shelf) => shelf.Courses.Select(c => c.Course.Id).ToArray();

        [Test]
        public void ItOpensOnTheNewestFormalPackElseTheFirstElseTheLocalOne()
        {
            var fan = Pack("fan", false, Course("f"));
            var newer = Pack("2027", true, Course("a"));
            var older = Pack("2026", true, Course("b"));
            var local = Local(Course("mine", path: "mine.otdan.json"));

            var shelf = new DanPackShelf(new[] { fan, newer, older }, local, "更多");
            Assert.That(shelf.Current, Is.SameAs(newer));
            Assert.That(shelf.Packs, Is.EqualTo(new[] { fan, newer, older, local }), "The site's order, then the local courses.");
            Assert.That(new DanPackShelf(new[] { fan }, local, "更多").Current, Is.SameAs(fan));
            Assert.That(new DanPackShelf(new DanPack[0], local, "更多").Current, Is.SameAs(local));

            var bare = new DanPackShelf(new[] { fan }, Local(), "更多");
            Assert.That(bare.Packs, Is.EqualTo(new[] { fan }), "No local course, no local pack.");
            var empty = new DanPackShelf(new DanPack[0], Local(), "更多");
            Assert.That(empty.Current, Is.Null);
            Assert.That(empty.Courses.Single().IsMore, Is.True);
            Assert.That(empty.DanIndexMax, Is.EqualTo(-1));
        }

        [Test]
        public void TheRibbonIsThePacksOwnOrderAndEndsWithMore()
        {
            var formal = Pack("2026", true, Course("tatsujin", 24), Course("shodan", 11), Course("free"));
            var other = Pack("fan", false, Course("kyu", 7));
            var shelf = new DanPackShelf(new[] { formal, other }, Local(), "更多");
            Assert.That(Ids(shelf), Is.EqualTo(new[] { "tatsujin", "shodan", "free", DanPackShelf.MoreId }));
            Assert.That(shelf.Courses.Last().IsMore, Is.True);
            Assert.That(shelf.DanIndexMax, Is.EqualTo(24));
            shelf.Open(other);
            Assert.That(Ids(shelf), Is.EqualTo(new[] { "kyu", DanPackShelf.MoreId }));
            Assert.That(shelf.DanIndexMax, Is.EqualTo(7), "The open pack's own highest, not every pack's.");
        }

        [Test]
        public void ACodesCourseJoinsBeforeMoreOrReplacesItsListedSelf()
        {
            var formal = Pack("2026", true, Course("10", 20));
            var other = Pack("fan", false, Course("x"));
            var shelf = new DanPackShelf(new[] { formal, other }, Local(), "更多");
            Assert.That(shelf.Insert(Course("77", 24)), Is.EqualTo(1));
            Assert.That(Ids(shelf), Is.EqualTo(new[] { "10", "77", DanPackShelf.MoreId }));
            Assert.That(shelf.DanIndexMax, Is.EqualTo(20), "A course that joined by its code is not the pack's.");
            var fresh = Course("10", 20);
            Assert.That(shelf.Insert(fresh), Is.EqualTo(0));
            Assert.That(shelf.Courses[0], Is.SameAs(fresh));
            Assert.That(shelf.Courses.Count, Is.EqualTo(3));
            // It stays with the pack it was added to.
            shelf.Open(other);
            Assert.That(Ids(shelf), Is.EqualTo(new[] { "x", DanPackShelf.MoreId }));
            shelf.Open(formal);
            Assert.That(Ids(shelf), Is.EqualTo(new[] { "10", "77", DanPackShelf.MoreId }));
        }

        [Test]
        public void ACodesCourseOfAnotherPackIsShownAsThatPackListsItOnceReadAgain()
        {
            var byCode = new Dictionary<string, List<DanCourseEntry>>();
            var formal = Pack("2026", true, Course("a"));
            var fan = Pack("fan", false, Course("f"));
            var shelf = new DanPackShelf(new[] { formal, fan }, Local(), "更多", byCode);
            var fetched = Course("f");
            Assert.That(shelf.Insert(fetched), Is.EqualTo(1));
            Assert.That(shelf.Courses[1], Is.SameAs(fetched), "Later than its own pack's.");
            shelf.Open(fan);
            Assert.That(shelf.Courses[0], Is.SameAs(fetched), "One course, the same wherever it is listed.");

            // A song of it has been given another chart: the new packs say so, the old answer to the code does not.
            var changed = Course("f");
            changed.Error = "changed";
            shelf = new DanPackShelf(new[] { Pack("2026", true, Course("a")), Pack("fan", false, changed) }, Local(), "更多", byCode, c => c);
            Assert.That(Ids(shelf), Is.EqualTo(new[] { "a", "f", DanPackShelf.MoreId }));
            Assert.That(shelf.Courses[1], Is.SameAs(changed));
        }

        [Test]
        public void ComingBackFromAPlayOpensThePackAndTheCourseLeft()
        {
            var byCode = new Dictionary<string, List<DanCourseEntry>>();
            // As the screen is built anew: new entries of the same courses.
            DanPackShelf Shelf() => new DanPackShelf(new[] { Pack("2027", true, Course("a"), Course("both")), Pack("2026", true, Course("b"), Course("c"), Course("both")) },
                Local(Course("mine", path: "1.otdan.json"), Course("mine", path: "2.otdan.json")), "更多", byCode);

            var shelf = Shelf();
            Assert.That(shelf.Return("2026", Course("both")), Is.EqualTo(2), "In two packs: the one it was left in.");
            Assert.That(shelf.Current.Id, Is.EqualTo("2026"));
            Assert.That(shelf.Return(DanPack.LocalId, Course("mine", path: "2.otdan.json")), Is.EqualTo(1), "Two files with one id are two courses.");
            Assert.That(shelf.Current.IsLocal, Is.True);

            shelf.Return("2026", Course("b"));
            shelf.Insert(Course("coded"));
            shelf = Shelf();
            Assert.That(shelf.Return("2026", Course("coded")), Is.EqualTo(3), "Typed in before the play, still listed after it.");

            // Taken off the site meanwhile: the pack that has the course, else the pack alone, else the default.
            Assert.That(shelf.Return("gone", Course("both")), Is.EqualTo(1));
            Assert.That(shelf.Current.Id, Is.EqualTo("2027"));
            Assert.That(shelf.Return("2026", Course("gone")), Is.EqualTo(0));
            Assert.That(shelf.Current.Id, Is.EqualTo("2026"));
            Assert.That(shelf.Return("gone", Course("gone")), Is.EqualTo(0));
            Assert.That(shelf.Current.Id, Is.EqualTo("2027"));
        }

        [Test]
        public void ACodesCourseFetchedBeforeThereWasAPackJoinsTheFirstOneOpened()
        {
            var byCode = new Dictionary<string, List<DanCourseEntry>>();
            var shelf = new DanPackShelf(new DanPack[0], Local(), "更多", byCode);
            shelf.Insert(Course("77"));
            shelf.Insert(Course("a"));
            Assert.That(Ids(shelf), Is.EqualTo(new[] { "77", "a", DanPackShelf.MoreId }));

            // The site's packs come in, one of the two in the pack.
            DanPackShelf Shelf() => new DanPackShelf(new[] { Pack("fan", false, Course("x")), Pack("2026", true, Course("a")) }, Local(), "更多", byCode);
            shelf = Shelf();
            Assert.That(shelf.Current.Id, Is.EqualTo("2026"));
            Assert.That(Ids(shelf), Is.EqualTo(new[] { "a", "77", DanPackShelf.MoreId }));
            Assert.That(shelf.Return(null, Course("77")), Is.EqualTo(1), "The player stays on it.");
            Assert.That(Shelf().Courses.Count, Is.EqualTo(3), "And it is that pack's from then on.");
        }

        [Test]
        public void ThePacksOwnCourseComesBeforeOneFetchedEarlier()
        {
            var byCode = new Dictionary<string, List<DanCourseEntry>>();
            DanPackShelf Shelf(params DanCourseEntry[] courses) => new DanPackShelf(new[] { Pack("2026", true, courses) }, Local(), "更多", byCode);
            var shelf = Shelf(Course("a"));
            shelf.Insert(Course("77"));
            // Read again, the pack lists it as well: that one is the later.
            var listed = Course("77", 24);
            shelf = Shelf(Course("a"), listed);
            Assert.That(Ids(shelf), Is.EqualTo(new[] { "a", "77", DanPackShelf.MoreId }));
            Assert.That(shelf.Courses[1], Is.SameAs(listed));
            // Fetched while it is listed, the fetched one is the later, until the pack is read again.
            var fetched = Course("77", 24);
            Assert.That(shelf.Insert(fetched), Is.EqualTo(1));
            shelf.Open(shelf.Current);
            Assert.That(shelf.Courses[1], Is.SameAs(fetched));
            // One no pack lists is read again with each new shelf.
            shelf.Insert(Course("99"));
            var again = Course("99");
            var renewed = new DanPackShelf(new[] { Pack("2026", true, Course("a")) }, Local(), "更多", byCode, c => c.Course.Id == "99" ? again : c);
            Assert.That(renewed.Courses, Has.Some.SameAs(again));
            listed = Course("77", 24);
            Assert.That(Shelf(Course("a"), listed).Courses[1], Is.SameAs(listed));
        }

        [TestCase(" ab-12cd ", "AB12CD")]
        [TestCase("ABC12", null)]
        [TestCase("ABC1234", null)]
        [TestCase("ＡＢＣ１２３", null)]
        public void ACodeIsSixCapitalLettersOrDigits(string typed, string code) => Assert.That(DanPackShelf.CleanCode(typed), Is.EqualTo(code));
    }
}
