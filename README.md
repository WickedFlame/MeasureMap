# MeasureMap
Profiling and Benchmarking .NET Code made simple
  
| What | Badge |
| --- | --- |
| Build | [![Build status](https://ci.appveyor.com/api/projects/status/x0u2yu08pq7xye9w/branch/master?svg=true)](https://ci.appveyor.com/project/chriswalpen/measuremap/branch/master) [![Build status](https://ci.appveyor.com/api/projects/status/x0u2yu08pq7xye9w/branch/dev?svg=true)](https://ci.appveyor.com/project/chriswalpen/measuremap/branch/dev) |
| Nuget | [![NuGet Version](https://img.shields.io/nuget/v/measuremap.svg?svg=true&label=Latest)](https://www.nuget.org/packages/measuremap/) [![NuGet Version](https://img.shields.io/nuget/vpre/measuremap.svg?svg=true&label=RC)](https://www.nuget.org/packages/measuremap/) |
  
MeasureMap allows profiling and benchmarking from simple code fragments to full applications.
  
Visit [https://wickedflame.github.io/MeasureMap/](https://wickedflame.github.io/MeasureMap/) for the full documentation.
  
MeasureMap uses the builder pattern and a fluent API to make profiling or benchmarking as simple as possible.
  
## Profiling
The Builder for profiling is initiated with the ProfilerSession when running the StartSession method.
  
```csharp
var result = ProfilerSession.StartSession()
	.Task(() => 
	{
		// This represents the Task that needs testint
		System.Threading.Thread.Sleep(TimeSpan.FromSeconds(0.001));
	})
	.SetIterations(200)
	.Assert(pr => pr.Iterations.Count() == 1)
	.RunSession();

result.Trace();

Assert.IsTrue(result.AverageMilliseconds < 20);
```
RunSession executes the profiler for the registered Task.

### Measuring part of a task

Use `ctx.Measure` to exclude preparation and checks from the iteration time. For example, the following task times sorting and returns the largest value to the profiler.

```csharp
var profile = ProfilerSession.StartSession()
    .Task(ctx =>
    {
        var values = new[] { 5, 1, 9, 3 };
        ctx.Measure(() => Array.Sort(values));
        return values[values.Length - 1];
    })
    .SetIterations(20)
    .RunSession();
```

You can also return a value from the measured section with `var item = ctx.Measure(() => queue.Dequeue());`. The callbacks run synchronously on the current worker. Avoid async lambdas because the profiler does not await them.

Each iteration with no calls to `Measure` keeps the default whole-task timing. Separate sections add up, and nested sections count once. Only the iteration ticks and metrics derived from them change. Session elapsed time, duration limits and memory sampling still cover the complete work.

## Benchmarking
Benchmarks are basically just multiple Profiler-Sessions that are run in one Session.  
The Benchmarks are registered to and executed by the BenchmarkRunner.
  
Benchmarks can be run in two ways
- FluentAPI
- Attributes

### FluentAPI
```csharp
var sha256 = SHA256.Create();
var md5 = MD5.Create();

var data = new byte[10000];
new Random(42).NextBytes(data);

var runner = new BenchmarkRunner();
runner.SetIterations(10);
runner.Task("sha256", () => sha256.ComputeHash(data));
runner.Task("md5", () => md5.ComputeHash(data));

var result = runner.RunSessions();

result.Trace();
```
### Attributes

Each benchmark creates an instance of the class that is benchmarked and executes the methods marked with the [Benchmark] attribute.  
Each method marked with the [Benchmark] attribute is executed as a separate benchmark.  
OnStartPipeline can return a IExecutionContext that is then injected into the benchmark methods. 
The returned IExecutionContext and the Parameter ProfilerSettings are both optional.  


```csharp
[Iterations(10)]
[Threads(10)]
//[Duration(10)]
[RunWarmup(false)]
public class  WorkflowBenchmark
{
    private readonly SHA256 _sha256;
    private readonly MD5 _md5;
    private readonly byte[] _data;
    
    public WorkflowBenchmark()
    {
        _sha256 = SHA256.Create();
        _md5 = MD5.Create();

        _data = new byte[10000];
        new Random(42).NextBytes(_data);
    }
    
    [OnStartPipeline]
    public void Setup()
    {
    }

    [OnStartPipeline]
    public IExecutionContext Setup(ProfilerSettings settings)
    {
       settings.CreateContext();
    }

    [OnEndPipeline]
    public void End()
    {
    }

    [Benchmark]
    public void sha256()
    {
        // Simulate some work
        _sha256.ComputeHash(_data);
    }

    [Benchmark]
    public void md5(IExecutionContext ctx)
    {
        // Simulate some work
        _md5.ComputeHash(_data);
    }
}
```
```csharp
[Test]
public void WorkflowTest_Benchmark()
{
    var runner = new BenchmarkRunner();
    var result = runner.RunSession<WorkflowBenchmark>();
    result.Trace();
}
```

## Tracing the Result
The result is by default traced as Markdown  
```
### MeasureMap Benchmark
 Iterations:		10
#### Summary
| Name   | Avg Time         | Avg Ticks | Total            | Fastest | Slowest | Memory Increase |
|------- |----------------: |---------: |----------------: |-------: |-------: |---------------: |
| sha256 | 00:00:00.0000924 | 924       | 00:00:00.0009243 | 776     | 1471    | 1392            |
| md5    | 00:00:00.0000485 | 485       | 00:00:00.0004858 | 409     | 534     | 1392            |
```


# Workflow
The Workflow of MeasureMap is setup in three stacks or pipelines. The stack is made up of an execution chain following the Chain of Responsibility pattern. Each item in the pipeline is connected to the next in the chain.  
The items in each stack are processed one after another. Handlers have logic that can be executed before or after the next handler in the chain is processed.
## SessionStack (ISessionMiddleware)
The SessionStack is run once per Session
* ElapsedTimeSessionHandler
* PreExecutionSessionHandler
* WarmupSessionHandler
* BasicSessionHandler / MainThreadSessionHandler / MultyThreadSessionHandler  


### ContextStack (IContextMiddleware)
The ContextStack is run once per Thread. The DefaultContextStackBuilder creates a new instance of the stack for each Thread.
* OnStartPipelineContextHandler
* OnEndPipelineContextHandler
* ProcessDataContextHandler
* WorkerContextHandler  


#### IterationStack (IIterationMiddleware)
The IterationStack is run once for every Iteration.
* ProcessDataTaskHandler (ITaskMiddleware)
* MemoryCollectionTaskHandler (ITaskMiddleware)
* ElapsedTimeTaskHandler (ITaskMiddleware)
* _task (ITask)
