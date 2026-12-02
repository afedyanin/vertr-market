using System.Diagnostics;
using Market.Core.Common;
using Market.Core.Models;
using Market.Core.OrderProcessing;
using Market.Core.Repositories;
using Microsoft.Extensions.Logging;

namespace Market.Core;

public class RiskEngine
{
    private readonly IPortfolioRepository _portfolioRepository;
    private readonly IStaticDataProvider _staticDataProvider;
    private readonly ILogger _logger;
    private readonly double _feeRate;

    public RiskEngine(
        IPortfolioRepository portfolioRepository,
        IStaticDataProvider staticDataProvider,
        ILoggerFactory loggerFactory,
        double feeRate = 0.0)
    {
        _portfolioRepository = portfolioRepository;
        _staticDataProvider = staticDataProvider;
        _logger = loggerFactory.CreateLogger<RiskEngine>();
        _feeRate = feeRate;
    }

    public IEnumerable<PostOrderRequest> HandleTradingSignal(PairTradingSignal signal)
    {
        var result = new List<PostOrderRequest>();

        if (signal.SignalType == PairTradingSignalType.Nop)
        {
            return result;
        }

        var assetX = _staticDataProvider.GetByAssetId(signal.BookX.AssetId);
        Trace.Assert(assetX != null);

        var assetY = _staticDataProvider.GetByAssetId(signal.BookY.AssetId);
        Trace.Assert(assetY != null);

        var porfolio = _portfolioRepository.GetOrCreate(signal.StrategyId);

        var posX = porfolio.Positions.FirstOrDefault(p => p.AssetId == assetX.Id) ??
            new Position()
            {
                AssetId = assetX.Id,
            };

        var posY = porfolio.Positions.FirstOrDefault(p => p.AssetId == assetY.Id) ??
            new Position()
            {
                AssetId = assetY.Id,
            };

        if (signal.SignalType == PairTradingSignalType.Close)
        {
            var closeX = -posX.GetQtyLots(assetX.LotSize);
            var closeY = -posY.GetQtyLots(assetY.LotSize);

            if (closeX != 0 || closeY != 0)
            {
                _logger.LogInformation("Creating request to close positions: AssetX={AssetX} XQtyLots={XQtyLots} AssetY={AssetY} YQtyLots={YQtyLots}", assetX.Id, closeX, assetY.Id, closeY);

                if (closeX != 0)
                {
                    result.Add(new PostOrderRequest
                    {
                        SignalSequentialId = signal.SequentialId,
                        Asset = assetX,
                        Price = decimal.Zero,
                        QtyLots = closeX,
                        RequestId = Guid.NewGuid(),
                        StrategyId = signal.StrategyId,
                        Timestamp = signal.Timestamp,
                    });
                }

                if (closeY != 0)
                {
                    result.Add(new PostOrderRequest
                    {
                        SignalSequentialId = signal.SequentialId,
                        Asset = assetY,
                        Price = decimal.Zero,
                        QtyLots = closeY,
                        RequestId = Guid.NewGuid(),
                        StrategyId = signal.StrategyId,
                        Timestamp = signal.Timestamp,
                    });
                }

                return result;
            }

            _logger.LogInformation("Positions are already closed. Trading signal skipped.");
            return result;
        }

        if (posY.State != PositionState.None || posX.State != PositionState.None)
        {
            _logger.LogInformation("One of position is already opened. Trading signal skipped.");
            return result;
        }

        var maxLots = Math.Min(assetX.MaxLots, assetY.MaxLots);

        (int xQtyLots, int yQtyLots) = ApproximateLotCalculator.CalculateLots(
            signal.Beta,
            assetX.LotSize,
            assetY.LotSize,
            maxLots);

        // Ожидаемая прибыль от возврата спреда должна покрывать комиссии.
        var midPriceX = signal.BookX.MidPrice ?? 0;
        var midPriceY = signal.BookY.MidPrice ?? 0;
        var positionFee = (_feeRate * xQtyLots * assetX.LotSize * midPriceX) + (_feeRate * yQtyLots * assetY.LotSize * midPriceY);

        var expectedProfit = Math.Abs(signal.Spread) * yQtyLots * assetY.LotSize;

        if (expectedProfit <= positionFee)
        {
            _logger.LogInformation("Expected profit [{ExpectedProfit}] <= position fee [{PosFee}]. Trading signal skipped.", expectedProfit, positionFee);
            return result;
        }

        if (signal.SignalType == PairTradingSignalType.LongYShortX)
        {
            if (xQtyLots != 0)
            {
                result.Add(new PostOrderRequest
                {
                    SignalSequentialId = signal.SequentialId,
                    Asset = assetX,
                    Price = decimal.Zero,
                    QtyLots = -xQtyLots,
                    RequestId = Guid.NewGuid(),
                    StrategyId = signal.StrategyId,
                    Timestamp = signal.Timestamp,
                });
            }

            if (yQtyLots != 0)
            {
                result.Add(new PostOrderRequest
                {
                    SignalSequentialId = signal.SequentialId,
                    Asset = assetY,
                    Price = decimal.Zero,
                    QtyLots = yQtyLots,
                    RequestId = Guid.NewGuid(),
                    StrategyId = signal.StrategyId,
                    Timestamp = signal.Timestamp,
                });
            }

            _logger.LogInformation("Creating request to open positions: SHORT: AssetX={AssetX} XQtyLots={XQtyLots}; LONG: AssetY={AssetY} YQtyLots={YQtyLots}", assetX.Id, xQtyLots, assetY.Id, yQtyLots);
        }

        if (signal.SignalType == PairTradingSignalType.LongXShortY)
        {
            if (xQtyLots != 0)
            {
                result.Add(new PostOrderRequest
                {
                    SignalSequentialId = signal.SequentialId,
                    Asset = assetX,
                    Price = decimal.Zero,
                    QtyLots = xQtyLots,
                    RequestId = Guid.NewGuid(),
                    StrategyId = signal.StrategyId,
                    Timestamp = signal.Timestamp,
                });
            }

            if (yQtyLots != 0)
            {
                result.Add(new PostOrderRequest
                {
                    SignalSequentialId = signal.SequentialId,
                    Asset = assetY,
                    Price = decimal.Zero,
                    QtyLots = -yQtyLots,
                    RequestId = Guid.NewGuid(),
                    StrategyId = signal.StrategyId,
                    Timestamp = signal.Timestamp,
                });
            }

            _logger.LogInformation("Creating request to open positions: LONG: AssetX={AssetX} XQtyLots={XQtyLots}; SHORT: AssetY={AssetY} YQtyLots={YQtyLots}", assetX.Id, xQtyLots, assetY.Id, yQtyLots);
        }

        return result;
    }
}
