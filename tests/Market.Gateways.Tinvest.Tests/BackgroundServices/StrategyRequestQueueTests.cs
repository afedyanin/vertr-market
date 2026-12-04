using Market.Core.Models;
using Market.Core.OrderProcessing;
using Market.Gateways.Tinvest.BackgroundServices;
using Microsoft.Extensions.Logging.Abstractions;

namespace Market.Gateways.Tinvest.Tests.BackgroundServices;

[TestFixture]
public class StrategyRequestQueueTests
{
    private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(5);
    private static readonly long[] ExpectedOrder = [1L, 2L];

    [Test]
    public async Task TryEnqueue_MultipleRequests_ExecutesThemInOrder()
    {
        // Arrange
        var executed = new List<long>();
        var queue = CreateQueue((request, _) =>
        {
            executed.Add(request.SignalSequentialId);
            return Task.CompletedTask;
        });

        // Act
        for (var i = 0; i < 10; i++)
        {
            Assert.That(queue.TryEnqueue(Request(i)), Is.True);
        }

        await queue.CompleteAsync().WaitAsync(Timeout);

        // Assert
        Assert.That(executed, Is.EqualTo(Enumerable.Range(0, 10).Select(i => (long)i)));
    }

    [Test]
    public async Task TryEnqueue_NextRequest_DoesNotStartBeforePreviousCompletes()
    {
        // Arrange
        var firstStarted = NewCompletionSource();
        var releaseFirst = NewCompletionSource();
        var secondStarted = NewCompletionSource();
        var executed = new List<long>();

        var queue = CreateQueue(async (request, cancellationToken) =>
        {
            executed.Add(request.SignalSequentialId);

            if (request.SignalSequentialId == 1)
            {
                firstStarted.TrySetResult();
                await releaseFirst.Task.WaitAsync(cancellationToken);
            }
            else
            {
                secondStarted.TrySetResult();
            }
        });

        // Act
        Assert.That(queue.TryEnqueue(Request(1)), Is.True);
        Assert.That(queue.TryEnqueue(Request(2)), Is.True);

        await firstStarted.Task.WaitAsync(Timeout);

        // Assert: the second request must wait for the first one.
        Assert.That(secondStarted.Task.IsCompleted, Is.False);

        releaseFirst.TrySetResult();

        await secondStarted.Task.WaitAsync(Timeout);
        await queue.CompleteAsync().WaitAsync(Timeout);

        Assert.That(executed, Is.EqualTo(ExpectedOrder));
    }

    [Test]
    public async Task SeparateQueues_ExecuteRequestsInParallel()
    {
        // Arrange
        var firstStarted = NewCompletionSource();
        var secondStarted = NewCompletionSource();
        var release = NewCompletionSource();

        var first = CreateQueue(async (_, cancellationToken) =>
        {
            firstStarted.TrySetResult();
            await release.Task.WaitAsync(cancellationToken);
        });

        var second = CreateQueue(async (_, cancellationToken) =>
        {
            secondStarted.TrySetResult();
            await release.Task.WaitAsync(cancellationToken);
        });

        // Act
        Assert.That(first.TryEnqueue(Request(1)), Is.True);
        Assert.That(second.TryEnqueue(Request(2)), Is.True);

        await Task.WhenAll(firstStarted.Task, secondStarted.Task).WaitAsync(Timeout);

        release.TrySetResult();

        await Task.WhenAll(first.CompleteAsync(), second.CompleteAsync()).WaitAsync(Timeout);
    }

    [Test]
    public async Task Queue_WhenDrained_NotifiesAndRejectsNewRequests()
    {
        // Arrange
        var drained = NewCompletionSource();
        StrategyRequestQueue? drainedQueue = null;

        var queue = CreateQueue(
            (_, _) => Task.CompletedTask,
            onDrained: q =>
            {
                drainedQueue = q;
                drained.TrySetResult();
            });

        // Act
        Assert.That(queue.TryEnqueue(Request(1)), Is.True);

        await drained.Task.WaitAsync(Timeout);

        // Assert
        Assert.That(drainedQueue, Is.SameAs(queue));
        Assert.That(queue.TryEnqueue(Request(2)), Is.False);
    }

    [Test]
    public async Task HandlerThrows_QueueContinuesWithNextRequest()
    {
        // Arrange
        var executed = new List<long>();
        var queue = CreateQueue(async (request, _) =>
        {
            executed.Add(request.SignalSequentialId);

            if (request.SignalSequentialId == 1)
            {
                await Task.Yield();
                throw new InvalidOperationException("Expected failure.");
            }
        });

        // Act
        Assert.That(queue.TryEnqueue(Request(1)), Is.True);
        Assert.That(queue.TryEnqueue(Request(2)), Is.True);

        await queue.CompleteAsync().WaitAsync(Timeout);

        // Assert
        Assert.That(executed, Is.EqualTo(ExpectedOrder));
    }

    private static StrategyRequestQueue CreateQueue(
        Func<PostOrderRequest, CancellationToken, Task> handler,
        Action<StrategyRequestQueue>? onDrained = null,
        CancellationToken cancellationToken = default)
        => new(
            Guid.NewGuid(),
            handler,
            NullLogger.Instance,
            onDrained ?? (_ => { }),
            cancellationToken);

    private static PostOrderRequest Request(long sequentialId)
        => new()
        {
            StrategyId = Guid.NewGuid(),
            RequestId = Guid.NewGuid(),
            SignalSequentialId = sequentialId,
            Asset = new Asset
            {
                Id = 1,
                Ticker = "TEST",
                ClassCode = "TQBR",
                LotSize = 1,
            },
        };

    private static TaskCompletionSource NewCompletionSource()
        => new(TaskCreationOptions.RunContinuationsAsynchronously);
}
