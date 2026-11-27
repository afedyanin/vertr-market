using System.IO.Compression;
using System.Threading.Channels;
using Market.Core.Models;
using MessagePack;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Market.FileWriter.BackgroundServices;

public class OrderBooksFileWriterService : BackgroundService
{
    private const int BatchSize = 1000;
    private static readonly TimeSpan BatchTimeout = TimeSpan.FromSeconds(5);

    private readonly ChannelReader<OrderBookDepth> _reader;
    private readonly ILogger<OrderBooksFileWriterService> _logger;

    // The order book output directory comes from configuration
    // (FileWriterSettings:OutputDirectory) and is not hard-coded.
    private readonly string _outputDirectory;

    // Current file state
    private DateTime _currentFileDate = DateTime.MinValue;
    private FileStream? _fileStream;
    private GZipStream? _gzipStream;

    public OrderBooksFileWriterService(
        Channel<OrderBookDepth> channel,
        IOptions<FileWriterSettings> settings,
        ILoggerFactory loggerFactory)
    {
        _reader = channel.Reader;
        _logger = loggerFactory.CreateLogger<OrderBooksFileWriterService>();

        var outputDirectory = settings.Value.OutputDirectory;

        if (string.IsNullOrWhiteSpace(outputDirectory))
        {
            throw new InvalidOperationException(
                $"{FileWriterSettings.SectionName}:{nameof(FileWriterSettings.OutputDirectory)} must be specified.");
        }

        _outputDirectory = Path.GetFullPath(outputDirectory);
        Directory.CreateDirectory(_outputDirectory);

        _logger.LogInformation("Order book output directory: {OutputDirectory}", _outputDirectory);
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        _logger.LogInformation("Starting order book file writer service.");

        var batch = new List<OrderBookDepth>(BatchSize);
        var lastFlush = DateTime.UtcNow;

        try
        {
            // Use a periodic timer to control flush timeouts and rolling
            using var timer = new PeriodicTimer(BatchTimeout);

            // Start two parallel waits: new data or timer ticks
            while (!stoppingToken.IsCancellationRequested)
            {
                bool hasData = false;

                // Read everything currently accumulated in the channel (non-blocking)
                while (_reader.TryRead(out var book))
                {
                    hasData = true;

                    // Check whether a new day has started before adding to the batch
                    await EnsureCorrectFileAsync(DateTime.UtcNow).ConfigureAwait(false);

                    batch.Add(book);

                    if (batch.Count >= BatchSize)
                    {
                        await FlushBatchAsync(batch, stoppingToken).ConfigureAwait(false);
                        lastFlush = DateTime.UtcNow;
                    }
                }

                // If data was written or the time-based timeout has elapsed
                if (batch.Count > 0 && (DateTime.UtcNow - lastFlush) >= BatchTimeout)
                {
                    await FlushBatchAsync(batch, stoppingToken).ConfigureAwait(false);
                    lastFlush = DateTime.UtcNow;
                }

                // Check for a date change on the timer even if the channel is empty (to close the old file)
                await EnsureCorrectFileAsync(DateTime.UtcNow).ConfigureAwait(false);

                // Asynchronously wait for either new data or the next timer tick
                if (!hasData)
                {
                    using var waitCts = CancellationTokenSource.CreateLinkedTokenSource(stoppingToken);

                    var dataTask = _reader.WaitToReadAsync(waitCts.Token).AsTask();
                    var tickTask = timer.WaitForNextTickAsync(waitCts.Token).AsTask();

                    var completed = await Task.WhenAny(dataTask, tickTask).ConfigureAwait(false);

                    // Cancel the losing wait so no dangling tasks are left behind
                    await waitCts.CancelAsync().ConfigureAwait(false);

                    if (completed == dataTask)
                    {
                        // If the channel is empty and closed (Writer.Complete()), WaitToReadAsync returns false
                        if (!await dataTask.ConfigureAwait(false))
                        {
                            // The channel is closed, exit the loop for the final flush
                            break;
                        }
                    }
                    else
                    {
                        // Timer tick: the loop will perform the timeout flush and file rollover
                        await tickTask.ConfigureAwait(false);
                    }
                }
            }
        }
        catch (OperationCanceledException)
        {
            _logger.LogInformation("Order book file writer service cancelled.");
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "OrderBook file writing error. Message={Message}", ex.Message);
        }
        finally
        {
            // Final flush of the remaining batch and close all streams
            if (batch.Count > 0)
            {
                try
                {
                    await FlushBatchAsync(batch, CancellationToken.None).ConfigureAwait(false);
                }
                catch (Exception ex)
                {
                    _logger.LogError(ex, "Flash batch error. Message={Message}", ex.Message);
                }
            }

            await CloseCurrentFileAsync().ConfigureAwait(false);
        }

        _logger.LogInformation("Order book file writer service stopped.");
    }

    private async Task EnsureCorrectFileAsync(DateTime now)
    {
        var today = now.Date;

        // If the date changed or this is the very first run
        if (_fileStream == null || today != _currentFileDate)
        {
            // Close the previous day's file if it was open
            await CloseCurrentFileAsync().ConfigureAwait(false);

            _currentFileDate = today;
            // Build the file name in the form: books/books_2026-10-05.bin.gz
            string filePath = Path.Combine(_outputDirectory, $"books_{today:yyyy-MM-dd}.bin.gz");

            _logger.LogInformation("Open file to write: {FilePath}", filePath);

            // Open the streams for the new day
            _fileStream = new FileStream(
                filePath,
                FileMode.Append, // Use Append in case the service was restarted during the day
                FileAccess.Write,
                FileShare.Read,  // Allow other processes to read the file while it is being written
                bufferSize: 65536,
                useAsync: true);

            _gzipStream = new GZipStream(_fileStream, CompressionLevel.Fastest);
        }
    }

    /// <summary>
    /// Asynchronously closes and cleans up the streams that flush to disk.
    /// </summary>
    private async Task CloseCurrentFileAsync()
    {
        // First close GZipStream correctly so that it writes its trailing bytes (archive footer)
        if (_gzipStream != null)
        {
            try
            {
                await _gzipStream.DisposeAsync().ConfigureAwait(false);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "GZipStream error. Message={Message}", ex.Message);
            }
            finally
            {
                _gzipStream = null;
            }
        }

        // Then close the underlying file stream
        if (_fileStream != null)
        {
            try
            {
                await _fileStream.DisposeAsync().ConfigureAwait(false);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "FileStream error. Message={Message}", ex.Message);
            }
            finally
            {
                _fileStream = null;
            }
        }
    }

    private async Task FlushBatchAsync(List<OrderBookDepth> batch, CancellationToken cancellationToken)
    {
        if (_gzipStream == null)
        {
            return;
        }

        await MessagePackSerializer.SerializeAsync(_gzipStream, batch, cancellationToken: cancellationToken).ConfigureAwait(false);
        await _gzipStream.FlushAsync(cancellationToken).ConfigureAwait(false);

        batch.Clear();
    }

    public override void Dispose()
    {
        // If the streams are still alive (e.g. the application terminated abnormally) — dispose them synchronously
        _gzipStream?.Dispose();
        _fileStream?.Dispose();

        base.Dispose();
    }
}
