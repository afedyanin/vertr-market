using Market.Core.Algos;
using Market.Core.FileStore;
using Market.Core.Models;
using Market.Infrastructure;

namespace Market.BacktestEngine;

internal static class Program
{
    public static async Task<int> Main(string[] args)
    {
        if (BacktestArgumentsParser.IsHelpRequested(args))
        {
            await Console.Out.WriteLineAsync(BacktestArgumentsParser.Usage).ConfigureAwait(false);
            return 0;
        }

        using var cancellation = new CancellationTokenSource();

        Console.CancelKeyPress += (_, eventArgs) =>
        {
            eventArgs.Cancel = true;
            cancellation.Cancel();
        };

        try
        {
            var arguments = BacktestArgumentsParser.Parse(args);

            if (!File.Exists(arguments.DataFilePath))
            {
                throw new BacktestConfigurationException(
                    $"Historical data file not found: {arguments.DataFilePath}");
            }

            var metadata = AlgoMetadataLoader.Load(arguments.AlgoMetadataFilePath);
            var algo = AlgoFactory.Create(metadata);

            var executionOptions = new BacktestExecutionOptions
            {
                SlippagePercent = arguments.SlippagePercent,
                CommissionPercent = arguments.CommissionPercent,
                LotSizeX = (int)metadata.AlgoParams.GetValueOrDefault(AlgoMetadata.Keys.LotSizeX, 1.0),
                LotSizeY = (int)metadata.AlgoParams.GetValueOrDefault(AlgoMetadata.Keys.LotSizeY, 1.0),
            };

            await Console.Out.WriteLineAsync(
                $"Backtest: algo={metadata.AlgoType}, assetX={metadata.AssetX}, assetY={metadata.AssetY}, " +
                $"data={arguments.DataFilePath}").ConfigureAwait(false);

            var result = await BacktestRunner.RunAsync(
                new BacktestRequest(
                    algo,
                    OrderBookFileReader.ReadAsync(arguments.DataFilePath, cancellation.Token),
                    executionOptions,
                    arguments.FromUtc,
                    arguments.ToUtc),
                cancellation.Token).ConfigureAwait(false);

            await PortfolioJsonWriter.WriteAsync(
                arguments.OutputFilePath,
                result.Portfolio,
                cancellation.Token).ConfigureAwait(false);

            var cash = result.Portfolio.Positions.Sum(position => position.Cash);
            var outputPath = Path.GetFullPath(arguments.OutputFilePath);

            await Console.Out.WriteLineAsync(
                $"Done: books={result.ProcessedBooks}, signals={result.SignalCount}, " +
                $"trades={result.TradeCount}, liquidationTrades={result.LiquidationTradeCount}, " +
                $"cash={cash:0.####}, commission={result.Portfolio.Commission:0.####}").ConfigureAwait(false);
            await Console.Out.WriteLineAsync($"Portfolio saved: {outputPath}").ConfigureAwait(false);

            return 0;
        }
        catch (OperationCanceledException)
        {
            await Console.Error.WriteLineAsync("Backtest canceled.").ConfigureAwait(false);
            return 130;
        }
        catch (BacktestConfigurationException ex)
        {
            await Console.Error.WriteLineAsync($"Configuration error: {ex.Message}").ConfigureAwait(false);
            await Console.Error.WriteLineAsync().ConfigureAwait(false);
            await Console.Error.WriteLineAsync(BacktestArgumentsParser.Usage).ConfigureAwait(false);
            return 2;
        }
        catch (Exception ex)
        {
            await Console.Error.WriteLineAsync($"Backtest failed: {ex.Message}").ConfigureAwait(false);
            return 1;
        }
    }
}
