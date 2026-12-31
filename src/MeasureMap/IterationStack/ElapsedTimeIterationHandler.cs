namespace MeasureMap.IterationStack
{
    /// <summary>
    /// Taskhandler that measures the elapsed time for each profiling task execution
    /// </summary>
    public class ElapsedTimeIterationHandler : IterationHandler
    {
        /// <summary>
        /// Executes the task
        /// </summary>
        /// <param name="context">The current execution context</param>
        /// <returns>The resulting collection of the executions</returns>
        public override IIterationResult Run(IExecutionContext context)
        {
            using (var timer = new IterationTimer(context))
            {
                var result = base.Run(context);
                result.Ticks = timer.ElapsedTicks;
                return result;
            }
        }
    }
}
