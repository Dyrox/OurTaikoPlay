using System;
using System.Threading;
using System.Threading.Tasks;

namespace OurTaiko.Online
{
    /// <summary>
    /// A server's chart being prepared to be played (OnlineClient.PrepareAsync), on worker threads: what the
    /// main thread asks how far it is, once a frame. The loading curtain shows it; song select starts one
    /// ahead of that (AheadDownload).
    /// </summary>
    public sealed class ChartDownload
    {
        readonly CancellationTokenSource cancel = new CancellationTokenSource();
        DownloadProgress progress;
        /// <summary>Runs from when it was prepared.</summary>
        System.Diagnostics.Stopwatch age;

        public Task<(string Tja, string AudioPath, OnlineChart Chart)> Task { get; private set; }
        /// <summary>How far it is; null before there is anything to say.</summary>
        public DownloadProgress Progress => Volatile.Read(ref progress);

        public ChartDownload(OnlineClient client, OnlineChart chart, bool movie, bool lyrics, bool backgroundImage)
            => Task = System.Threading.Tasks.Task.Run(() => PrepareAsync(client, chart, movie, lyrics, backgroundImage));

        async Task<(string Tja, string AudioPath, OnlineChart Chart)> PrepareAsync(OnlineClient client, OnlineChart chart, bool movie, bool lyrics, bool backgroundImage)
        {
            var prepared = await client.PrepareAsync(chart, cancel.Token, p => Volatile.Write(ref progress, p), movie, lyrics, backgroundImage);
            age = System.Diagnostics.Stopwatch.StartNew();
            return prepared;
        }

        /// <summary>It is under way, or was prepared no longer ago than this.</summary>
        internal bool IsUsable(TimeSpan within) => !Task.IsCompleted || Task.IsCompletedSuccessfully && age.Elapsed < within;

        /// <summary>Has it go on to the chart's background movie, when there is one. The files it has are not downloaded again.</summary>
        internal void AddMovie(OnlineClient client, bool lyrics, bool backgroundImage)
        {
            var before = Task;
            if (before.IsCompletedSuccessfully && !before.Result.Chart.HasMovie) return;
            Task = System.Threading.Tasks.Task.Run(async () =>
            {
                var prepared = await before;
                return prepared.Chart.HasMovie ? await PrepareAsync(client, prepared.Chart, true, lyrics, backgroundImage) : prepared;
            });
        }

        public void Cancel() => cancel.Cancel();
    }

    /// <summary>
    /// The download of the song whose course is being picked, started before it is played: a file the
    /// distribution network does not hold yet takes seconds, which pass while the player chooses. One at a
    /// time, and without the background movie, which may be a hundred times the size of the rest: a song
    /// left unplayed has cost little. Main thread.
    /// </summary>
    public sealed class AheadDownload
    {
        /// <summary>A chart prepared longer ago than this is asked about again: its author may have replaced its files.</summary>
        static readonly TimeSpan Fresh = TimeSpan.FromMinutes(1);

        ChartDownload download;
        (OnlineClient Client, string Server, string Id, bool Lyrics, bool BackgroundImage) what;

        public void Start(OnlineClient client, OnlineChart chart, bool lyrics, bool backgroundImage)
        {
            Drop();
            what = (client, chart.Server, chart.Id, lyrics, backgroundImage);
            download = new ChartDownload(client, chart, false, lyrics, backgroundImage);
        }

        public bool IsUnderWay => download != null && !download.Task.IsCompleted;

        /// <summary>Stops it: the song was left.</summary>
        public void Drop()
        {
            download?.Cancel();
            download = null;
        }

        /// <summary>
        /// The download to play a chart from: the one under way or just done when it is this chart's,
        /// a new one otherwise (also after one that failed). It is the caller's from here on.
        /// </summary>
        public ChartDownload Take(OnlineClient client, OnlineChart chart, bool movie, bool lyrics, bool backgroundImage)
        {
            var ahead = download;
            if (ahead == null || what != (client, chart.Server, chart.Id, lyrics, backgroundImage) || !ahead.IsUsable(Fresh))
            {
                Drop();
                return new ChartDownload(client, chart, movie, lyrics, backgroundImage);
            }
            download = null;
            if (movie) ahead.AddMovie(client, lyrics, backgroundImage);
            return ahead;
        }
    }
}
