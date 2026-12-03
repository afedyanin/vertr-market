using Market.Core.Models;

namespace Market.Core.Common;

public static class HedgeCalculator
{
    public static HedgeResult CalculateOptimalLots(
        double beta,
        double lotSizeX,
        double lotSizeY,
        int maxLotsX = 100,
        int maxLotsY = 100)
    {
        if (beta == 0 || lotSizeX <= 0 || lotSizeY <= 0 || maxLotsX <= 0 || maxLotsY <= 0)
        {
            throw new InvalidOperationException("Invalid input data.");
        }

        HedgeResult bestResult = new HedgeResult();
        double minError = double.MaxValue;
        double absBeta = Math.Abs(beta);
        bool foundValidPair = false;

        for (int lotsX = 1; lotsX <= maxLotsX; lotsX++)
        {
            double totalQtyX = lotsX * lotSizeX;
            double exactLotsY = (totalQtyX / absBeta) / lotSizeY;
            int lotsY = (int)Math.Round(exactLotsY);

            // Пока не накопился хотя бы 1 целый лот Y — идем дальше
            if (lotsY == 0)
            {
                continue;
            }

            // Если превысили лимит по Y — останавливаем цикл, дальше ошибка будет только расти
            if (lotsY > maxLotsY)
            {
                break;
            }

            foundValidPair = true;
            double actualBeta = totalQtyX / (lotsY * lotSizeY);
            double error = Math.Abs(actualBeta - absBeta) / absBeta;

            if (error < minError)
            {
                minError = error;
                bestResult = new HedgeResult
                {
                    LotsX = lotsX,
                    LotsY = lotsY,
                    ActualBeta = beta < 0 ? -actualBeta : actualBeta,
                    ErrorPercent = error * 100.0,
                    IsLimitExceeded = false
                };
            }

            if (error < 0.0001)
            {
                break;
            }
        }

        // Fallback: если в рамках maxLotsX и maxLotsY не удалось собрать ни одной пары
        if (!foundValidPair)
        {
            int minLotsY = 1;
            double requiredQtyX = (minLotsY * lotSizeY) * absBeta;
            int minLotsX = Math.Max(1, (int)Math.Round(requiredQtyX / lotSizeX));

            double actualBeta = (minLotsX * lotSizeX) / (minLotsY * lotSizeY);
            double error = Math.Abs(actualBeta - absBeta) / absBeta;

            bestResult = new HedgeResult
            {
                LotsX = minLotsX,
                LotsY = minLotsY,
                ActualBeta = beta < 0 ? -actualBeta : actualBeta,
                ErrorPercent = error * 100.0,
                IsLimitExceeded = true // Превышен maxLotsX (или maxLotsY был задан < 1)
            };
        }

        return bestResult;
    }
}
