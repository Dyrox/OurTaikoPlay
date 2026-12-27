using System.Collections.Generic;
using Newtonsoft.Json.Linq;

namespace OurTaiko
{
    /// <summary>A course's song as the 段位 select found it (DanCourseResolver).</summary>
    public sealed class DanResolvedSong
    {
        public DanSongRef Ref;
        public SongDefinition Song;
        /// <summary>
        /// The block the course plays: its TJA COURSE value as written and its side (ChartSide), for
        /// SongDefinition.ParseBlock, and its level. A course pins a server song's side; otherwise it
        /// is the side the 1P seat reads, found once here so the run never re-chooses by seat.
        /// </summary>
        public string Course;
        public string Side = "single";
        public int Level;
        /// <summary>The played block's content hash on a server's song (its identity for records); empty locally.</summary>
        public string ChartHash = "";
        /// <summary>The course by its canonical name (Easy..Edit), which the soul gauge tables know.</summary>
        public string GaugeCourse => SongInfo.CourseName(Ref.Difficulty);
    }

    /// <summary>A course with its songs found, or the reason it cannot be played (shown greyed out).</summary>
    public sealed class DanCourseEntry
    {
        public DanCourse Course;
        public string Path;
        public readonly List<DanResolvedSong> Songs = new List<DanResolvedSong>();
        public string Error;
        /// <summary>The site's answer it was read from, of a course fetched by its code (DanCourseLoader.LoadCode); null for any other.</summary>
        public JObject Fetched;
        /// <summary>「更多」 at the end of the ribbon (DanPackShelf): not a course, but where another pack is chosen.</summary>
        public bool IsMore;
        public bool IsPlayable => Error == null;
    }
}
