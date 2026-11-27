using Market.Core.Algos.Common;
using Market.Core.Models;

namespace Market.Core.Algos.PairTrading;

public class KalmanHalfLifeMidPriceAlgo : PairTradingAlgoBase
{
    // Kalman 2: Online AR(1) estimation for the spread (Ornstein-Uhlenbeck model)
    // Position entry time (by order book timestamps) — for the half-life time stop.
    private DateTime? _entryTime = null;

    private readonly double _entryThreshold;
    private readonly double _exitThreshold;

    private readonly KalmanFilterEstimator _kalmanFilter;
    private readonly CointegrationEstimator _cointegration;

    private readonly int _lotSizeX;
    private readonly int _lotSizeY;
    private readonly int _maxLots;
    private readonly double _priceRatio;


    public KalmanHalfLifeMidPriceAlgo(AlgoMetadata metadata) : base(metadata)
    {
        _entryThreshold = AlgoParams.GetValueOrDefault(AlgoMetadata.Keys.EntryThreshold, 2.0);
        _exitThreshold = AlgoParams.GetValueOrDefault(AlgoMetadata.Keys.ExitThreshold, 0.2);
        _lotSizeX = (int)AlgoParams.GetValueOrDefault(AlgoMetadata.Keys.LotSizeX, 1.0);
        _lotSizeY = (int)AlgoParams.GetValueOrDefault(AlgoMetadata.Keys.LotSizeY, 1.0);
        _maxLots = (int)AlgoParams.GetValueOrDefault(AlgoMetadata.Keys.MaxLots, 10);
        _priceRatio = AlgoParams.GetValueOrDefault(AlgoMetadata.Keys.PriceRatio, 1.0);

        var initialBeta = AlgoParams.GetValueOrDefault(AlgoMetadata.Keys.InitialBeta, 1.0);
        var initialErrorCovariance = AlgoParams.GetValueOrDefault(AlgoMetadata.Keys.InitialErrorCovariance, 1.0);
        var q = AlgoParams.GetValueOrDefault(AlgoMetadata.Keys.Q, 0.00005);
        var r = AlgoParams.GetValueOrDefault(AlgoMetadata.Keys.R, 0.01);

        _kalmanFilter = new KalmanFilterEstimator(
            initialBeta: initialBeta,
            initialErrorCovariance: initialErrorCovariance,
            q: q,
            r: r);

        _cointegration = new CointegrationEstimator();
    }

    protected override PairTradingSignal? ProcessTickX()
    {
        if (_lastDepthX is null)
        {
            return null;
        }

        return ProcessTick();
    }

    protected override PairTradingSignal? ProcessTickY()
    {
        if (_lastDepthY is null)
        {
            return null;
        }

        return ProcessTick();
    }

    private PairTradingSignal? ProcessTick()
    {
        // Until data for both instruments is received, calculation is impossible
        if (_lastDepthX == null || _lastDepthY == null)
        {
            return null;
        }

        var priceX = _lastDepthX.MidPrice!.Value * _priceRatio;
        var priceY = _lastDepthY.MidPrice!.Value;

        _kalmanFilter.Update(priceX, priceY);
        _cointegration.Update(_kalmanFilter.Spread);

        var sigma = _kalmanFilter.Sigma;
        var beta = _kalmanFilter.Beta;

        // CALCULATE REAL TRADING SPREADS TAKING BID/ASK INTO ACCOUNT
        // Spread if we enter LONG Y and SHORT X (Buy Y at Ask, sell X at Bid)
        var spreadBuyY_SellX = _lastDepthY!.BestAsk - (beta * _lastDepthX!.BestBid);
        // Spread if we enter SHORT Y and LONG X (Sell Y at Bid, buy X at Ask)
        var spreadSellY_BuyX = _lastDepthY.BestBid - (beta * _lastDepthX.BestAsk);

        var zScoreBuy = spreadBuyY_SellX / sigma;
        var zScoreSell = spreadSellY_BuyX / sigma;

        // Protect against division by zero and signal "poisoning" with NaN/Infinity.
        if (!zScoreBuy.HasValue ||
            !double.IsFinite(zScoreBuy.Value) ||
            !zScoreSell.HasValue ||
            !double.IsFinite(zScoreSell.Value))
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
            //SourceId = $"{nameof(KalmanHalfLifeMidPriceAlgo)}:{AssetX}:{AssetY}",
            StrategyId = StrategyId,
            BookX = _lastDepthX,
            BookY = _lastDepthY,
            XQtyLots = xQty,
            YQtyLots = yQty,
        };

        signal.Params[SignalParamKeys.PriceX] = priceX;
        signal.Params[SignalParamKeys.PriceY] = priceY;
        signal.Params[SignalParamKeys.Beta] = _kalmanFilter.Beta;
        signal.Params[SignalParamKeys.Spread] = _kalmanFilter.Spread;
        signal.Params[SignalParamKeys.Sigma] = _kalmanFilter.Sigma;
        signal.Params[SignalParamKeys.ZScoreBuy] = zScoreBuy!.Value;
        signal.Params[SignalParamKeys.ZScoreSell] = zScoreSell!.Value;
        signal.Params[SignalParamKeys.HalfLifeSeconds] = _cointegration.HalfLife;
        signal.Params[SignalParamKeys.IsCointegrated] = _cointegration.IsCointegrated ? 1 : 0;

        _openXQtyLots += xQty;
        _openYQtyLots += yQty;
        _entryTime = HasOpenPosition ? LatestTimestamp() : null;

        return signal;
    }

    /// <summary>
    /// The current pair timestamp — the maximum of the latest X and Y order book timestamps.
    /// </summary>
    private DateTime LatestTimestamp()
        => _lastDepthX!.Timestamp >= _lastDepthY!.Timestamp ? _lastDepthX.Timestamp : _lastDepthY.Timestamp;

    /// <summary>
    /// Position holding time in seconds (by order book timestamps, not by tick count).
    /// </summary>
    private double SecondsInTrade()
        => _entryTime.HasValue ? (LatestTimestamp() - _entryTime.Value).TotalSeconds : 0.0;


    private (int xQty, int yQty) GetQty(double? zScoreBuy, double? zScoreSell)
    {
        var isCointegrated = _cointegration.IsCointegrated;
        var halfLife = _cointegration.HalfLife;

        var xQty = 0;
        var yQty = 0;

        if (!HasOpenPosition && isCointegrated && halfLife > 1.0 && halfLife < 60.0)
        {

            (xQty, yQty) = ApproximateLotCalculator.CalculateLots(
                _kalmanFilter.Beta,
                _lotSizeX,
                _lotSizeY,
                _maxLots);

            // Entering Short Y / Long X makes sense only if the SELL spread has exceeded the upper threshold.
            // We will hit the order book: sell Y at Bid and buy X at Ask.
            if (zScoreSell > _entryThreshold)
            {
                return (xQty, -yQty);
            }
            // Entry into Long Y / Short X: buy Y at Ask, sell X at Bid.
            else if (zScoreBuy < -_entryThreshold)
            {
                return (-xQty, yQty);
            }
        }
        else if (!isCointegrated)
        {
            // Exit: cointegration has completely disappeared
            yQty = -_openYQtyLots;
            xQty = -_openXQtyLots;
        }
        else if (SecondsInTrade() > (halfLife * 2.5))
        {
            // Exit: the position has been held longer than 2-3 half-life periods
            yQty = -_openYQtyLots;
            xQty = -_openXQtyLots;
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
}
