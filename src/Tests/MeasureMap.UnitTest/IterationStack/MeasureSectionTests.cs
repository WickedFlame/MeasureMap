using MeasureMap.IterationStack;
using System;
using System.Diagnostics;
using System.Linq;
using System.Threading;

namespace MeasureMap.UnitTest.IterationStack
{
    public class MeasureSectionTests
    {
        [Test]
        public void Measures_only_the_selected_work_and_keeps_the_result()
        {
            long inner = 0, outer = 0;
            var profile = ProfilerSession.StartSession()
                .RunWarmup(false)
                .Task(ctx =>
                {
                    Thread.Sleep(5);
                    long start = Stopwatch.GetTimestamp();
                    int value = ctx.Measure(() =>
                    {
                        inner = Work();
                        return 42;
                    });
                    outer = Stopwatch.GetTimestamp() - start;
                    Thread.Sleep(5);
                    return value;
                })
                .SetIterations(1)
                .RunSession();

            var iteration = profile.Iterations.Single();
            Assert.That(iteration.Data, Is.EqualTo(42));
            Assert.That(iteration.Ticks, Is.InRange(inner, outer));
        }

        [Test]
        public void Adds_separate_sections_and_counts_nested_work_once()
        {
            long inner = 0, outer = 0;
            var handler = new ElapsedTimeIterationHandler();
            handler.SetNext(new ContextTask(ctx =>
            {
                long start = Stopwatch.GetTimestamp();
                ctx.Measure(() => { inner += Work(); });
                outer += Stopwatch.GetTimestamp() - start;
                Thread.Sleep(5);
                start = Stopwatch.GetTimestamp();
                ctx.Measure(() => ctx.Measure(() => { inner += Work(); }));
                outer += Stopwatch.GetTimestamp() - start;
            }));

            var result = handler.Run(new ExecutionContext());
            Assert.That(result.Ticks, Is.InRange(inner, outer));
        }

        [Test]
        public void Rethrows_the_original_exception_and_restores_the_previous_timer()
        {
            var context = new ExecutionContext();
            var error = new InvalidOperationException("boom");
            var inner = new ElapsedTimeIterationHandler();
            inner.SetNext(new ContextTask(ctx => ctx.Measure(() => { throw error; })));
            var outer = new ElapsedTimeIterationHandler();
            long work = 0;
            outer.SetNext(new ContextTask(ctx =>
            {
                Assert.That(() => inner.Run(ctx), Throws.Exception.SameAs(error));
                ctx.Measure(() => { work = Work(); });
            }));

            var result = outer.Run(context);
            Assert.That(result.Ticks, Is.GreaterThanOrEqualTo(work));
            Assert.That(() => context.Measure(() => { }), Throws.InvalidOperationException);
        }

        [Test]
        public void Rejects_the_wrong_context_and_null_delegates_before_running_work()
        {
            bool called = false;
            var handler = new ElapsedTimeIterationHandler();
            handler.SetNext(new ContextTask(ctx =>
            {
                var other = ctx.Clone();
                Assert.That(() => other.Measure(() => { called = true; }), Throws.InvalidOperationException);
                Assert.That(() => ctx.Measure((Action)null), Throws.ArgumentNullException);
                Assert.That(() => ctx.Measure((Func<int>)null), Throws.ArgumentNullException);
                Assert.That(() => ExecutionContextExtensions.Measure(null, () => { }), Throws.ArgumentNullException);
            }));

            handler.Run(new ExecutionContext());
            Assert.That(called, Is.False);
        }

        [Test]
        public void Reusing_a_context_does_not_carry_sections_into_a_whole_task_iteration()
        {
            var context = new ExecutionContext();
            var handler = new ElapsedTimeIterationHandler();
            handler.SetNext(new ContextTask(ctx => ctx.Measure(() => { })));
            handler.Run(context);

            long work = 0;
            handler.SetNext(new ContextTask(ctx => { work = Work(); }));
            var result = handler.Run(context);
            Assert.That(result.Ticks, Is.GreaterThanOrEqualTo(work));
            Assert.That(context.SessionData, Is.Empty);
        }

        [TestCase(ThreadBehaviour.Thread)]
        [TestCase(ThreadBehaviour.Task)]
        public void Workers_and_warmup_measure_their_own_iterations(ThreadBehaviour behaviour)
        {
            var profile = ProfilerSession.StartSession()
                .Task(ctx =>
                {
                    long start = Stopwatch.GetTimestamp();
                    ctx.Measure(() => { Work(); });
                    long upperBound = Stopwatch.GetTimestamp() - start;
                    Thread.Sleep(5);
                    return upperBound;
                })
                .SetThreadBehaviour(behaviour)
                .SetThreads(2)
                .SetIterations(3)
                .RunSession();

            var results = profile.Iterations.ToArray();
            Assert.That(results, Has.Length.EqualTo(6));
            foreach (var result in results)
                Assert.That(result.Ticks, Is.InRange(1L, (long)result.Data));
        }

        // Bound the observed ticks with timestamps from the same run, independent of timer frequency.
        private static long Work()
        {
            long start = Stopwatch.GetTimestamp();
            Thread.Sleep(2);
            return Stopwatch.GetTimestamp() - start;
        }
    }
}
