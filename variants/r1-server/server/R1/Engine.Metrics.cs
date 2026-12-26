using System.Collections.Concurrent;
using System.Diagnostics;

namespace Dvoroviki.R1;

public sealed partial class R1Engine
{
    private readonly ConcurrentQueue<double> stepMilliseconds=new();
    public double[] ServerStepMeasurements()=>stepMilliseconds.ToArray();
    private AutomaticsTick MeasuredStep(AutomaticsState state,AutomaticsBlueprint[] programs)
    {
        long start=Stopwatch.GetTimestamp();var result=AutomaticsModel.Step(state,programs);stepMilliseconds.Enqueue(Stopwatch.GetElapsedTime(start).TotalMilliseconds);
        while(stepMilliseconds.Count>4096)stepMilliseconds.TryDequeue(out _);return result;
    }
}
