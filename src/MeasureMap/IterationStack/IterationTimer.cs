using System;
using System.Diagnostics;

namespace MeasureMap.IterationStack
{
    internal readonly struct IterationTimer : IDisposable
    {
        // Workers can share an iteration stack. Each synchronous Run needs its
        // own timer, even if a task starts another session on the same thread.
        // Keep the state off the heap so timing does not add a per-iteration allocation
        // to MemoryCollectionIterationHandler's measurements.
        private struct Measurement
        {
            public IExecutionContext Context;
            public long? SectionTicks;
            public bool InSection;
        }

        [ThreadStatic]
        private static Measurement _current;

        private readonly Measurement _previous;
        private readonly long _start;

        public IterationTimer(IExecutionContext context)
        {
            _previous = _current;
            _current = new Measurement { Context = context };
            _start = Stopwatch.GetTimestamp();
        }

        // A section taking zero ticks is different from a task with no sections.
        public long ElapsedTicks => _current.SectionTicks ?? (Stopwatch.GetTimestamp() - _start);

        public void Dispose() => _current = _previous;

        internal readonly struct Section : IDisposable
        {
            private readonly long? _start;

            public Section(IExecutionContext context)
            {
                if (context == null) throw new ArgumentNullException(nameof(context));
                if (!ReferenceEquals(_current.Context, context))
                    throw new InvalidOperationException("Measure must run inside the current task on its worker thread.");

                // A nested call is already included in the outer interval.
                _start = _current.InSection ? null : Stopwatch.GetTimestamp();
                _current.InSection = true;
            }

            public void Dispose()
            {
                if (!_start.HasValue) return;
                long elapsed = Stopwatch.GetTimestamp() - _start.Value;
                _current.SectionTicks = _current.SectionTicks.GetValueOrDefault() + elapsed;
                _current.InSection = false;
            }
        }
    }
}
