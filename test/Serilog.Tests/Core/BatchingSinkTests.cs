using Serilog.Core.Sinks.Batching;

namespace Serilog.Core.Tests;

[Collection(SharedStaticStateTests.CollectionName)]
public class BatchingSinkTests
{
    static readonly TimeSpan TinyWait = TimeSpan.FromMilliseconds(500);
    static readonly TimeSpan MicroWait = TimeSpan.FromMilliseconds(1);

    [Fact]
    public void WhenAnEventIsEnqueuedItIsWrittenToABatchOnDispose()
    {
        var bs = new InMemoryBatchedSink(TimeSpan.Zero);
        var pbs = new BatchingSink(bs, new() { BatchSizeLimit = 2, BufferingTimeLimit = TinyWait, EagerlyEmitFirstEvent = true });
        var evt = Some.InformationEvent();
        pbs.Emit(evt);
        pbs.Dispose();
        var batch = Assert.Single(bs.Batches);
        var actual = Assert.Single(batch);
        Assert.Same(evt, actual);
        Assert.True(bs.IsDisposed);
        Assert.False(bs.WasCalledAfterDisposal);
    }

#if FEATURE_ASYNCDISPOSABLE
        [Fact]
        public async Task WhenAnEventIsEnqueuedItIsWrittenToABatchOnDisposeAsync()
        {
            var bs = new InMemoryBatchedSink(TimeSpan.Zero);
            var pbs = new BatchingSink(
                bs, new()
                {
                    BatchSizeLimit = 2, BufferingTimeLimit = TinyWait, EagerlyEmitFirstEvent = true
                });
            var evt = Some.InformationEvent();
            pbs.Emit(evt);
            await pbs.DisposeAsync();
            var batch = Assert.Single(bs.Batches);
            var actual = Assert.Single(batch);
            Assert.Same(evt, actual);
            Assert.True(bs.IsDisposed);
            Assert.True(bs.IsDisposedAsync);
            Assert.False(bs.WasCalledAfterDisposal);
        }
#endif

    [Fact]
    public void WhenAnEventIsEnqueuedItIsWrittenToABatchOnTimer()
    {
        var bs = new InMemoryBatchedSink(TimeSpan.Zero);
        var pbs = new BatchingSink(
            bs,
            new()
            {
                BatchSizeLimit = 2, BufferingTimeLimit = TinyWait, EagerlyEmitFirstEvent = true
            });
        var evt = Some.InformationEvent();
        pbs.Emit(evt);
        Thread.Sleep(TinyWait + TinyWait);
        bs.Stop();
        pbs.Dispose();
        Assert.Single(bs.Batches);
        Assert.True(bs.IsDisposed);
        Assert.False(bs.WasCalledAfterDisposal);
    }

    [Fact]
    public void WhenAnEventIsEnqueuedItIsWrittenToABatchOnDisposeWhileRunning()
    {
        var bs = new InMemoryBatchedSink(TinyWait + TinyWait);
        var pbs = new BatchingSink(bs, new() { BatchSizeLimit = 2, BufferingTimeLimit = MicroWait, EagerlyEmitFirstEvent = true });
        var evt = Some.InformationEvent();
        pbs.Emit(evt);
        Thread.Sleep(TinyWait);
        pbs.Dispose();
        Assert.Single(bs.Batches);
        Assert.True(bs.IsDisposed);
        Assert.False(bs.WasCalledAfterDisposal);
    }

    [Fact]
    public void ExecutionContextDoesNotFlowToBatchedSink()
    {
        var local = new AsyncLocal<int>
        {
            Value = 5
        };

        var observed = 17;
        var bs = new CallbackBatchedSink(_ =>
        {
            observed = local.Value;
            return Task.CompletedTask;
        });

        var pbs = new BatchingSink(bs, new());
        var evt = Some.InformationEvent();
        pbs.Emit(evt);
        pbs.Dispose();

        Assert.Equal(default, observed);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task EagerlyEmitFirstEventCausesQuickInitialBatch(bool eagerlyEmit)
    {
        long emitted = 0;
        var bs = new CallbackBatchedSink(_ =>
        {
            // ReSharper disable once AccessToModifiedClosure
            Interlocked.Increment(ref emitted);
            return Task.CompletedTask;
        });

        var options = new BatchingOptions
        {
            BufferingTimeLimit = TimeSpan.FromSeconds(3),
            EagerlyEmitFirstEvent = eagerlyEmit,
            BatchSizeLimit = 10,
            QueueLimit = 1000
        };

        var pbs = new BatchingSink(bs, options);

        var evt = Some.InformationEvent();
        pbs.Emit(evt);

        await Task.Delay(1900);
        Assert.Equal(eagerlyEmit, Interlocked.Read(ref emitted) == 1);

#if FEATURE_ASYNCDISPOSABLE
        await pbs.DisposeAsync();
#else
        pbs.Dispose();
#endif

        Assert.Equal(1, Interlocked.Read(ref emitted));
    }

    [Fact]
    public void APreambleExceptionIsWrittenToSelfLogAndTheLoopKeepsReading()
    {
        var outputs = new List<string>();
        using (TemporarySelfLog.SaveTo(outputs))
        {
            var calls = 0;
            var bs = new InMemoryBatchedSink(TimeSpan.Zero);
            var pbs = new BatchingSink(
                bs,
                new() { BatchSizeLimit = 2, BufferingTimeLimit = TimeSpan.FromMilliseconds(20), EagerlyEmitFirstEvent = true },
                interval =>
                {
                    if (Interlocked.Increment(ref calls) == 1)
                        throw new OutOfMemoryException("simulated preamble failure");
                    return Task.Delay(interval);
                });

            var evt = Some.InformationEvent();
            pbs.Emit(evt);
            WaitUntil(() => bs.Batches.Count == 1);
            pbs.Dispose();

            Assert.Contains(outputs, message =>
                message.Contains("the batching loop failed", StringComparison.Ordinal) &&
                message.Contains("OutOfMemoryException", StringComparison.Ordinal));
            var batch = Assert.Single(bs.Batches);
            Assert.Same(evt, Assert.Single(batch));
            Assert.True(bs.IsDisposed);
            Assert.False(bs.WasCalledAfterDisposal);
        }
    }

    [Fact]
    public void APreambleExceptionIsReportedToTheFailureListenerAndTheQueuedEventIsDelivered()
    {
        var gate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var calls = 0;
        var listener = new RecordingFailureListener();
        var bs = new InMemoryBatchedSink(TimeSpan.Zero);
        var pbs = new BatchingSink(
            bs,
            new() { BatchSizeLimit = 2, BufferingTimeLimit = TimeSpan.FromMilliseconds(20), EagerlyEmitFirstEvent = true },
            interval =>
            {
                if (Interlocked.Increment(ref calls) == 1)
                {
                    if (!gate.Task.Wait(TimeSpan.FromSeconds(10)))
                        throw new TimeoutException("The test did not release the batching loop.");
                    throw new OutOfMemoryException("simulated preamble failure");
                }

                return Task.Delay(interval);
            });

        try
        {
            pbs.SetFailureListener(listener);
            var evt = Some.InformationEvent();
            pbs.Emit(evt);
            gate.TrySetResult();

            WaitUntil(() => listener.Failures.Count > 0);
            WaitUntil(() => bs.Batches.Count == 1);
            pbs.Dispose();

            var failure = Assert.Single(listener.Failures, f => f.Message == "the batching loop failed");
            Assert.Equal(LoggingFailureKind.Temporary, failure.Kind);
            Assert.IsType<OutOfMemoryException>(failure.Exception);
            var batch = Assert.Single(bs.Batches);
            Assert.Same(evt, Assert.Single(batch));
            Assert.True(bs.IsDisposed);
        }
        finally
        {
            gate.TrySetResult();
            pbs.Dispose();
        }
    }

    [Fact]
    public void AThrowingFailureListenerDoesNotStopTheLoop()
    {
        var bs = new FailOnceBatchedSink();
        var pbs = new BatchingSink(bs, new()
        {
            BatchSizeLimit = 2,
            BufferingTimeLimit = TimeSpan.FromMilliseconds(20),
            EagerlyEmitFirstEvent = true
        });
        pbs.SetFailureListener(new ThrowingFailureListener());

        var evt = Some.InformationEvent();
        pbs.Emit(evt);
        WaitUntil(() => bs.Batches.Count == 1);
        pbs.Dispose();

        var batch = Assert.Single(bs.Batches);
        Assert.Same(evt, Assert.Single(batch));
    }

    [Fact]
    public void RepeatedPreambleFailuresDoNotPreventDisposal()
    {
        var bs = new InMemoryBatchedSink(TimeSpan.Zero);
        var pbs = new BatchingSink(
            bs,
            new() { BatchSizeLimit = 2, BufferingTimeLimit = TimeSpan.FromMilliseconds(20), EagerlyEmitFirstEvent = true },
            _ => throw new InvalidOperationException("delay failed"));
        pbs.SetFailureListener(new ThrowingFailureListener());
        pbs.Emit(Some.InformationEvent());

        var started = DateTime.UtcNow;
        pbs.Dispose();

        Assert.True(DateTime.UtcNow - started < TimeSpan.FromSeconds(5));
        Assert.True(bs.IsDisposed);
        Assert.False(bs.WasCalledAfterDisposal);
    }

#if FEATURE_ASYNCDISPOSABLE
    [Fact]
    public async Task RepeatedPreambleFailuresDoNotPreventAsyncDisposal()
    {
        var bs = new InMemoryBatchedSink(TimeSpan.Zero);
        var pbs = new BatchingSink(
            bs,
            new() { BatchSizeLimit = 2, BufferingTimeLimit = TimeSpan.FromMilliseconds(20), EagerlyEmitFirstEvent = true },
            _ => throw new InvalidOperationException("delay failed"));
        pbs.SetFailureListener(new ThrowingFailureListener());
        pbs.Emit(Some.InformationEvent());

        var started = DateTime.UtcNow;
        await pbs.DisposeAsync();

        Assert.True(DateTime.UtcNow - started < TimeSpan.FromSeconds(5));
        Assert.True(bs.IsDisposed);
        Assert.True(bs.IsDisposedAsync);
        Assert.False(bs.WasCalledAfterDisposal);
    }
#endif

    [Fact]
    public void AThrowingFailureListenerDoesNotPreventDisposalWhenTheShutdownFlushFails()
    {
        var bs = new AlwaysFailingBatchedSink();
        var pbs = new BatchingSink(bs, new()
        {
            BatchSizeLimit = 1,
            BufferingTimeLimit = TimeSpan.FromMilliseconds(20),
            EagerlyEmitFirstEvent = true
        });
        pbs.SetFailureListener(new ThrowingFailureListener());

        pbs.Emit(Some.InformationEvent());
        pbs.Emit(Some.InformationEvent());
        WaitUntil(() => bs.Calls > 0);
        pbs.Dispose();

        Assert.True(bs.Calls >= 1);
        Assert.True(bs.IsDisposed);
    }

    static void WaitUntil(Func<bool> condition)
    {
        var deadline = DateTime.UtcNow + TimeSpan.FromSeconds(10);
        while (!condition() && DateTime.UtcNow < deadline)
            Thread.Sleep(10);

        Assert.True(condition());
    }

    sealed class RecordingFailureListener : ILoggingFailureListener
    {
        readonly object _sync = new();
        readonly List<(LoggingFailureKind Kind, string Message, Exception? Exception)> _failures = new();

        public IReadOnlyList<(LoggingFailureKind Kind, string Message, Exception? Exception)> Failures
        {
            get
            {
                lock (_sync)
                    return _failures.ToList();
            }
        }

        public void OnLoggingFailed(object sender, LoggingFailureKind kind, string message, IReadOnlyCollection<LogEvent>? events, Exception? exception)
        {
            lock (_sync)
                _failures.Add((kind, message, exception));
        }
    }

    sealed class ThrowingFailureListener : ILoggingFailureListener
    {
        public void OnLoggingFailed(object sender, LoggingFailureKind kind, string message, IReadOnlyCollection<LogEvent>? events, Exception? exception)
        {
            throw new InvalidOperationException("The failure listener failed.");
        }
    }

    sealed class FailOnceBatchedSink : IBatchedLogEventSink
    {
        readonly object _sync = new();
        readonly List<IReadOnlyCollection<LogEvent>> _batches = new();
        int _calls;

        public IReadOnlyList<IReadOnlyCollection<LogEvent>> Batches
        {
            get
            {
                lock (_sync)
                    return _batches.ToList();
            }
        }

        public Task EmitBatchAsync(IReadOnlyCollection<LogEvent> events)
        {
            if (Interlocked.Increment(ref _calls) == 1)
                throw new InvalidOperationException("The first batch failed.");

            lock (_sync)
                _batches.Add(events.ToList());

            return Task.CompletedTask;
        }

        public Task OnEmptyBatchAsync() => Task.CompletedTask;
    }

    sealed class AlwaysFailingBatchedSink : IBatchedLogEventSink, IDisposable
    {
        int _calls;
        int _disposed;

        public int Calls => Volatile.Read(ref _calls);
        public bool IsDisposed => Volatile.Read(ref _disposed) != 0;

        public Task EmitBatchAsync(IReadOnlyCollection<LogEvent> events)
        {
            Interlocked.Increment(ref _calls);
            throw new InvalidOperationException("The batch failed.");
        }

        public Task OnEmptyBatchAsync() => Task.CompletedTask;

        public void Dispose() => Interlocked.Exchange(ref _disposed, 1);
    }
}
