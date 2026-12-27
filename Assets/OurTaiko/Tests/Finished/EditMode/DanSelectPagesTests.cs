using System.Collections.Generic;
using NUnit.Framework;

namespace OurTaiko.Tests
{
    public sealed class DanSelectPagesTests
    {
        static DanCourseEntry Entry(string id, bool isLocal = false)
        {
            var course = new DanCourse { Id = id, IsLocal = isLocal };
            course.Titles[""] = id;
            return new DanCourseEntry { Course = course, Path = id };
        }

        static List<DanSelectPage> Build(DanCourseEntry[] local, params DanPack[] packs) => DanSelectPages.Build(local, packs, "ja", DanText.LocalPageTitle, DanText.GaidenTitle);

        static DanPack Pack(string title, params DanCourseEntry[] courses)
        {
            var pack = new DanPack { Id = title };
            pack.Titles["ja"] = title;
            pack.Courses.AddRange(courses);
            return pack;
        }

        [Test]
        public void TheLocalPageThenOneAPackEndingWithTheGaidenEntry()
        {
            var pages = Build(new[] { Entry("local-a", true) }, Pack("2026", Entry("2dan"), Entry("1dan")), Pack("2025"));
            CollectionAssert.AreEqual(new[] { "2026", "2025" }, pages.GetRange(1, 2).ConvertAll(p => p.Title));
            Assert.That(pages[0].IsLocal, Is.True);
            CollectionAssert.AreEqual(new[] { "local-a" }, Ids(pages[0]));
            CollectionAssert.AreEqual(new[] { "2dan", "1dan", "gaiden" }, Ids(pages[1]), "In the pack's own order.");
            Assert.That(pages[1].Courses[2].IsPlayable, Is.True, "the 外伝 chip is not greyed");
            CollectionAssert.AreEqual(new[] { "gaiden" }, Ids(pages[2]));
        }

        [Test]
        public void ACodesCourseJoinsBeforeTheGaidenEntryOrReplacesItsListedSelf()
        {
            var page = Build(new DanCourseEntry[0], Pack("2026", Entry("10")))[1];
            Assert.That(DanSelectPages.Insert(page, Entry("77")), Is.EqualTo(1));
            CollectionAssert.AreEqual(new[] { "10", "77", "gaiden" }, Ids(page));
            var fresh = Entry("10");
            Assert.That(DanSelectPages.Insert(page, fresh), Is.EqualTo(0));
            Assert.That(page.Courses[0], Is.SameAs(fresh));
            Assert.That(page.Courses.Count, Is.EqualTo(3));
        }

        static List<string> Ids(DanSelectPage page) => page.Courses.ConvertAll(c => c.Course.Id);
    }
}
