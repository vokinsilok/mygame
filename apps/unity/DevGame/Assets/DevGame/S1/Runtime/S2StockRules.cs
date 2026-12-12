using System;
namespace DevGame.S1
{
    public readonly struct S2StockResult
    {
        public int Count { get; }
        public double ElapsedWorkingSeconds { get; }
        public S2StockResult(int count,double elapsedWorkingSeconds)
        {Count=count;ElapsedWorkingSeconds=elapsedWorkingSeconds;}
    }
    public static class S2StockRules
    {
        public const double PeriodWorkingSeconds=1800;
        public const int HarvestCapacity=5,HarvestStep=2,NpcTarget=100,NpcStep=20;
        // BAL-036: фиксированный +2 в разрешённом диапазоне1..3, без reroll.
        // BAL-042: в S2 запас NPC только продаётся игроку, пополнение до цели100.
        public static S2StockResult Advance(int count,double elapsedWorkingSeconds,double additionalWorkingSeconds,bool harvest)
        {
            int capacity=harvest?HarvestCapacity:NpcTarget,step=harvest?HarvestStep:NpcStep;
            if(count<0||count>capacity)throw new ArgumentOutOfRangeException(nameof(count));
            if(!Finite(elapsedWorkingSeconds)||elapsedWorkingSeconds<0||elapsedWorkingSeconds>=PeriodWorkingSeconds)throw new ArgumentOutOfRangeException(nameof(elapsedWorkingSeconds));
            if(!Finite(additionalWorkingSeconds)||additionalWorkingSeconds<0)throw new ArgumentOutOfRangeException(nameof(additionalWorkingSeconds));
            // Сначала делим большой интервал: сумма двух исходных double могла бы переполниться.
            double periods=Math.Floor(additionalWorkingSeconds/PeriodWorkingSeconds);
            double remainder=elapsedWorkingSeconds+additionalWorkingSeconds%PeriodWorkingSeconds;
            if(remainder>=PeriodWorkingSeconds){remainder-=PeriodWorkingSeconds;periods+=1;}
            int missing=capacity-count,needed=(missing+step-1)/step;
            // Не приводим неограниченное число периодов к int и не умножаем его на шаг.
            int result=periods>=needed?capacity:count+(int)periods*step;
            return new S2StockResult(result,remainder);
        }
        private static bool Finite(double value)=>!double.IsNaN(value)&&!double.IsInfinity(value);
    }
}
