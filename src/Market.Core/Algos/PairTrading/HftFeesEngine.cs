using Market.Core.Models;

namespace Market.Core.Algos.PairTrading;


/*
1. Beta scaling: The commission on asset X depends on the volume we hold in it.
Since the X volume is Volume_Y / Beta, when transferring costs to the common scale (in units of the Y asset price),
the X commission is multiplied by the current Beta (2.0 * _beta * (Price_X * Fee_X)).

2. The "2.0" factor: The code multiplies the base commission by 2 because within one market iteration (a "round trip")
you pay for opening (a Taker order) and must provision for the worst-case closing scenario at market (also Taker).

3. Micro-arbitrage filtering: If you run this test, you will see that RawZScoreSell may be 2.2
(which in a normal system would trigger a trade), but ZScoreSellWithFees will be at 1.85.
The robot will remain in HOLD mode.
This protects the trading balance from being "ground down" by commissions (overtrading) on high-frequency frames.
*/

public class HftFeesEngine
{
    public HftFeesEngine(double initialBeta, double tradeVolumeY, double feeRateX, double feeRateY)
    {
    }

    public FeesResult ProcessSecond(OrderBookDepth x, OrderBookDepth y)
    {
        /*
        // 1. VWAP calculations
        double vwapAskY = y.GetVwap(_tradeVolumeY, isBuy: true);
        double vwapBidY = y.GetVwap(_tradeVolumeY, isBuy: false);
        double midVwapY = (vwapAskY + vwapBidY) / 2.0;

        double requiredVolumeX = _tradeVolumeY / _beta;
        double vwapAskX = x.GetVwap(requiredVolumeX, isBuy: true);
        double vwapBidX = x.GetVwap(requiredVolumeX, isBuy: false);
        double midVwapX = (vwapAskX + vwapBidX) / 2.0;

        // 2. Kalman update
        _pBeta += QBeta;
        double sBeta = midVwapX * _pBeta * midVwapX + RBeta;
        double kBeta = (_pBeta * midVwapX) / sBeta;
        double midSpread = midVwapY - (_beta * midVwapX);
        _beta += kBeta * midSpread;
        _pBeta = (1.0 - kBeta * midVwapX) * _pBeta;

        // 3. Base spread calculation using order book prices (excluding commissions)
        double spreadBuyY_SellX = vwapAskY - (_beta * vwapBidX);
        double spreadSellY_BuyX = vwapBidY - (_beta * vwapAskX);

        double sigma = Math.Sqrt(sBeta);
        double rawZScoreBuy = spreadBuyY_SellX / sigma;
        double rawZScoreSell = spreadSellY_BuyX / sigma;

        // 4. ACCOUNTING FOR TRANSACTION COSTS (FEES)
        // Calculate commissions for a "full round trip" (Entry + Exit) per one unit of spread.
        // Formula for the commission cost in Y asset price points:
        // Costs_Y = 2 * (Price_Y * Fee_Y) + 2 * Beta * (Price_X * Fee_X)
        double totalFeesInY = 2.0 * (midVwapY * _feeRateY) + 2.0 * _beta * (midVwapX * _feeRateX);

        // Convert the commission cost from price points into Z-score units
        double feesInZScore = totalFeesInY / sigma;

        // Adjusted Z-scores.
        // Commission always reduces profit, so we tighten the entry threshold:
        //  - for a long on Y (entry at Z-score < -2) we add costs so the required threshold becomes even lower;
        //  - for a short on Y (entry at Z-score > +2) we subtract costs so the required threshold becomes even higher.
        double zScoreBuyWithFees = rawZScoreBuy + feesInZScore;
        double zScoreSellWithFees = rawZScoreSell - feesInZScore;

        // 5. TRADING LOGIC
        string signal = "HOLD";

        if (_currentPosition == StrategyState.None)
        {
            // Use the adjusted Z-score to decide on entry
            if (zScoreSellWithFees > 2.0)
            {
                signal = $"EXECUTE SHORT Y / LONG X (Friction Passed)";
                _currentPosition = StrategyState.ShortY_LongX;
            }
            else if (zScoreBuyWithFees < -2.0)
            {
                signal = $"EXECUTE LONG Y / SHORT X (Friction Passed)";
                _currentPosition = StrategyState.LongY_ShortX;
            }
        }
        else if (_currentPosition == StrategyState.ShortY_LongX && rawZScoreBuy <= 0.2)
        {
            // Control the exit by the "clean" spread, since the exit commission is already included in the filter at the entry stage
            signal = $"EXIT POSITION";
            _currentPosition = StrategyState.None;
        }
        else if (_currentPosition == StrategyState.LongY_ShortX && rawZScoreSell >= -0.2)
        {
            signal = $"EXIT POSITION";
            _currentPosition = StrategyState.None;
        }

        return new FeesResult
        {
            Beta = _beta,
            RawZScoreBuy = rawZScoreBuy,
            RawZScoreSell = rawZScoreSell,
            ZScoreBuyWithFees = zScoreBuyWithFees,
            ZScoreSellWithFees = zScoreSellWithFees,
            TotalFeesInY = totalFeesInY,
            Signal = signal
        };
        */

        return new FeesResult();
    }
}

public struct FeesResult
{
    public double Beta { get; set; }
    public double RawZScoreBuy { get; set; }
    public double RawZScoreSell { get; set; }
    public double ZScoreBuyWithFees { get; set; }
    public double ZScoreSellWithFees { get; set; }
    public double TotalFeesInY { get; set; }
    public string Signal { get; set; }
}

