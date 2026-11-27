using Market.Core.Algos.Common;
using Market.Core.Extensions;
using Market.Core.Models;

namespace Market.Core.Algos.PairTrading;

/*
1. Dynamic recalculation of X volume: Since the price ratio changes,
to maintain a market-neutral position, the second asset's volume must be calculated as Volume_Y / Beta.
The engine requests the X order book for exactly this adjusted volume.

2. Order book walking (GetVwap method): The algorithm sequentially sums the volumes (level.Size) of the order book levels.
If only 1.5 lots are available at the first level but we need 5, it takes 1.5 lots at the best price,
then moves to the second level, takes the remainder there, and outputs the volume-weighted average price of the net purchase.

3. Kalman safety: The filter is trained on the mid-VWAP (the average between the buy VWAP and the sell VWAP).
This ensures that the model does not shift its internal expected beta because
the spread temporarily widened on one of the exchanges.

4. EVENT-DRIVEN DYNAMIC KALMAN (LAV): The engine accepts asynchronous ticks from either instrument,
keeps the last order book state of the partner instrument, computes the real dt between events to scale QBeta,
and applies a data "staleness" penalty to RBeta.
*/

public class DynamicKalmanVwapAlgo : PairTradingAlgoBase
{
    private readonly double _entryThreshold;
    private readonly double _exitThreshold;
    private readonly double _requiredYQty;

    private readonly DynamicKalmanFilterEstimator _kalmanFilter;
    private readonly double _feeRateX;
    private readonly double _feeRateY;
    private Quote? _quoteX;
    private Quote? _quoteY;

    private readonly int _lotSizeX;
    private readonly int _lotSizeY;
    private readonly int _maxLots;

    public DynamicKalmanVwapAlgo(AlgoMetadata metadata) : base(metadata)
    {
        _lotSizeX = (int)AlgoParams.GetValueOrDefault(AlgoMetadata.Keys.LotSizeX, 1.0);
        _lotSizeY = (int)AlgoParams.GetValueOrDefault(AlgoMetadata.Keys.LotSizeY, 1.0);
        _maxLots = (int)AlgoParams.GetValueOrDefault(AlgoMetadata.Keys.MaxLots, 10);
        _requiredYQty = AlgoParams.GetValueOrDefault(AlgoMetadata.Keys.RequiredYQty, 1.0);
        _entryThreshold = AlgoParams.GetValueOrDefault(AlgoMetadata.Keys.EntryThreshold, 0.2);
        _exitThreshold = AlgoParams.GetValueOrDefault(AlgoMetadata.Keys.ExitThreshold, 0.01);
        _feeRateX = AlgoParams.GetValueOrDefault(AlgoMetadata.Keys.FeeRateX, 0);
        _feeRateY = AlgoParams.GetValueOrDefault(AlgoMetadata.Keys.FeeRateY, 0);

        var initialBeta = AlgoParams.GetValueOrDefault(AlgoMetadata.Keys.InitialBeta, 1.0);
        var initialErrorCovariance = AlgoParams.GetValueOrDefault(AlgoMetadata.Keys.InitialErrorCovariance, 1.0);
        var q = AlgoParams.GetValueOrDefault(AlgoMetadata.Keys.Q, 0.00005);
        var r = AlgoParams.GetValueOrDefault(AlgoMetadata.Keys.R, 0.01);

        _kalmanFilter = new DynamicKalmanFilterEstimator(
            initialBeta: initialBeta,
            initialErrorCovariance: initialErrorCovariance,
            q: q,
            r: r);
    }

    protected override PairTradingSignal? ProcessTickX()
    {
        if (_lastDepthX is null)
        {
            return null;
        }

        var requiredVolumeX = _requiredYQty / _kalmanFilter.Beta;
        _quoteX = _lastDepthX.GetVwapQuote(requiredVolumeX);

        // An empty/illiquid order book yields NaN — do not let it into the filter.
        if (!IsValidQuote(_quoteX))
        {
            return null;
        }

        _kalmanFilter.UpdateX(_quoteX.Mid, _lastDepthX.Timestamp);
        return ProcessTick();
    }

    protected override PairTradingSignal? ProcessTickY()
    {
        if (_lastDepthY is null)
        {
            return null;
        }

        _quoteY = _lastDepthY.GetVwapQuote(_requiredYQty);

        if (!IsValidQuote(_quoteY))
        {
            return null;
        }

        _kalmanFilter.UpdateY(_quoteY.Mid, _lastDepthY.Timestamp);
        return ProcessTick();
    }


    private PairTradingSignal? ProcessTick()
    {
        if (!_kalmanFilter.HasValidData)
        {
            return null;
        }

        var beta = _kalmanFilter.Beta;
        var sigma = _kalmanFilter.Sigma;

        // Calculate trading spreads using REAL execution prices (VWAP)
        var spreadBuyY_SellX = _quoteY!.Ask - (beta * _quoteX!.Bid);
        var spreadSellY_BuyX = _quoteY!.Bid - (beta * _quoteX!.Ask);
        var zScoreBuy = spreadBuyY_SellX / sigma;
        var zScoreSell = spreadSellY_BuyX / sigma;

        // Protect against division by zero and signal "poisoning" with NaN/Infinity.
        if (!double.IsFinite(zScoreBuy) || !double.IsFinite(zScoreSell))
        {
            return null;
        }

        (var xQty, var yQty) = GetQty(zScoreBuy, zScoreSell);

        if (xQty == 0 && yQty == 0)
        {
            return null;
        }

        var signal = new PairTradingSignal
        {
            //SourceId = $"{nameof(DinamicKalmanVwapAlgo)}:{AssetX}:{AssetY}",
            StrategyId = StrategyId,
            BookX = _lastDepthX!,
            BookY = _lastDepthY!,
            XQtyLots = xQty,
            YQtyLots = yQty,
        };

        signal.Params[SignalParamKeys.Beta] = _kalmanFilter.Beta;
        signal.Params[SignalParamKeys.Spread] = _kalmanFilter.Spread;
        signal.Params[SignalParamKeys.Sigma] = _kalmanFilter.Sigma;
        signal.Params[SignalParamKeys.ZScoreBuy] = zScoreBuy;
        signal.Params[SignalParamKeys.ZScoreSell] = zScoreSell;

        return signal;
    }

    private (int xQty, int yQty) GetQty(double? zScoreBuy, double? zScoreSell)
    {
        var beta = _kalmanFilter.Beta;

        var xQty = 0;
        var yQty = 0;

        // Commissions reduce the actual entry edge: convert them into Z-score units
        // and tighten the entry threshold by that amount (the filter is disabled at zero rates).
        var feesInZScore = CalculateFeesInZScore(beta);

        if (!HasOpenPosition)
        {
            (xQty, yQty) = ApproximateLotCalculator.CalculateLots(
                _kalmanFilter.Beta,
                _lotSizeX,
                _lotSizeY,
                _maxLots);

            // Entering Short Y / Long X makes sense only if the SELL spread has exceeded the upper threshold.
            // We will hit the order book: sell Y at Bid and buy X at Ask.
            if (zScoreSell - feesInZScore > _entryThreshold)
            {
                return (xQty, -yQty);
            }
            // Entry into Long Y / Short X: buy Y at Ask, sell X at Bid.
            else if (zScoreBuy + feesInZScore < -_entryThreshold)
            {
                return (-xQty, yQty);
            }
        }
        else if (_openYQtyLots < 0 && zScoreBuy <= _exitThreshold)
        {
            // Exiting a Short Y / Long X position means we need to BUY Y (at Ask) and SELL X (at Bid).
            // That is why we track zScoreBuy for the exit.
            yQty = -_openYQtyLots;
            xQty = -_openXQtyLots;
        }
        else if (_openYQtyLots > 0 && zScoreSell >= -_exitThreshold)
        {
            // Exiting a Long Y / Short X position: SELL Y (at Bid) and BUY X (at Ask).
            yQty = -_openYQtyLots;
            xQty = -_openXQtyLots;
        }

        return (xQty, yQty);
    }

    /// <summary>
    /// The cost of "entry + exit" commissions in Z-score units for the current spread.
    /// </summary>
    private double CalculateFeesInZScore(double beta)
    {
        if (_feeRateX <= 0 && _feeRateY <= 0)
        {
            return 0.0;
        }

        var sigma = _kalmanFilter.Sigma;
        if (!(sigma > 0))
        {
            return 0.0;
        }

        var midX = (_quoteX!.Bid + _quoteX.Ask) / 2.0;
        var midY = (_quoteY!.Bid + _quoteY.Ask) / 2.0;

        var totalFeesInY = 2.0 * (midY * _feeRateY) + 2.0 * beta * (midX * _feeRateX);
        return totalFeesInY / sigma;
    }

    private static bool IsValidQuote(Quote quote)
        => double.IsFinite(quote.Bid) && double.IsFinite(quote.Ask) && quote.Ask > 0 && quote.Bid > 0;
}
