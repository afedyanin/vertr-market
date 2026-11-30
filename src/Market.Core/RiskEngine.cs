using System.Diagnostics;
using Market.Core.Algos.Common;
using Market.Core.Models;
using Market.Core.Repositories;
using Microsoft.Extensions.Logging;

namespace Market.Core;

public class RiskEngine
{
    private readonly IPortfolioRepository _portfolioRepository;
    private readonly IStaticDataProvider _staticDataProvider;
    private readonly ILogger _logger;

    private readonly double _feeRate = 0.005;

    public RiskEngine(
        IPortfolioRepository portfolioRepository,
        IStaticDataProvider staticDataProvider,
        ILoggerFactory loggerFactory)
    {
        _portfolioRepository = portfolioRepository;
        _staticDataProvider = staticDataProvider;

        _logger = loggerFactory.CreateLogger<RiskEngine>();
    }

    public OrderRequest? HandleTradingSignal(PairTradingSignal signal)
    {
        var assetX = _staticDataProvider.GetByAssetId(signal.BookX.AssetId);
        Trace.Assert(assetX != null);

        var assetY = _staticDataProvider.GetByAssetId(signal.BookY.AssetId);
        Trace.Assert(assetY != null);

        var maxLots = Math.Min(assetX.MaxLots, assetY.MaxLots); // TODO: Fix and test it 

        (int xQtyLots, int yQtyLots) = ApproximateLotCalculator.CalculateLots(
            signal.Beta,
            assetX.LotSize,
            assetY.LotSize,
            maxLots);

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

        switch (signal.SignalType)
        {
            case PairTradingSignalType.Close:
                if (posX.State == PositionState.None && posY.State == 
                {

                }


        }

        return null;
    }

    public OrderRequest? HandleClose(Position posX, Position posY)
    {
        var xQty = -posX.Quantity;
    }
}
