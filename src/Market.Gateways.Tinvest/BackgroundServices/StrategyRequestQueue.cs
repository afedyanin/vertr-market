using System.Threading.Channels;
using Market.Core.OrderProcessing;

namespace Market.Gateways.Tinvest.BackgroundServices;

/// <summary>
/// Executes the order requests of a single strategy strictly one after another.
/// Different instances run independently, so different strategies execute in parallel.
/// </summary>
internal sealed class StrategyRequestQueue
{
    private readonly object _sync = new();
    private readonly Channel<PostOrderRequest> _channel;
    private readonly Func<PostOrderRequest, CancellationToken, Task> _handler;
    private readonly ILogger _logger;
    private readonly Action<StrategyRequestQueue> _onDrained;
    private readonly Task _completion;
    private int _pending;
    private bool _isDraining;

    public StrategyRequestQueue(
        Guid strategyId,
        Func<PostOrderRequest, CancellationToken, Task> handler,
        ILogger logger,
        Action<StrategyRequestQueue> onDrained,
        CancellationToken cancellationToken)
    {
        StrategyId = strategyId;
        _handler = handler;
        _logger = logger;
        _onDrained = onDrained;
        _channel = Channel.CreateUnbounded<PostOrderRequest>(new UnboundedChannelOptions
        {
            SingleReader = true, // one worker per strategy
            SingleWriter = false, // the dispatcher writes, the worker completes the channel
        });

        _completion = RunAsync(cancellationToken);
    }

    public Guid StrategyId { get; }

    public bool TryEnqueue(PostOrderRequest request)
    {
        lock (_sync)
        {
            if (_isDraining)
            {
                return false;
            }

            _pending++;
        }

        if (_channel.Writer.TryWrite(request))
        {
            return true;
        }

        lock (_sync)
        {
            _pending--;
        }

        return false;
    }

    public async Task CompleteAsync()
    {
        _channel.Writer.TryComplete();

        try
        {
            await _completion;
        }
        catch (OperationCanceledException)
        {
            // Cancellation is expected when the host is stopping.
        }
    }

    private async Task RunAsync(CancellationToken cancellationToken)
    {
        try
        {
            await foreach (var request in _channel.Reader.ReadAllAsync(cancellationToken))
            {
                try
                {
                    await _handler(request, cancellationToken);
                }
                catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
                {
                    throw;
                }
                catch (Exception ex)
                {
                    _logger.LogError(
                        ex,
                        "Unhandled error while executing order request. StrategyId={StrategyId} RequestId={RequestId}",
                        StrategyId,
                        request.RequestId);
                }
                finally
                {
                    MarkProcessed();
                }
            }
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
        }
        finally
        {
            Stop();
            _onDrained(this);
        }
    }

    private void MarkProcessed()
    {
        var drained = false;

        lock (_sync)
        {
            _pending--;

            if (_pending == 0)
            {
                _isDraining = true;
                drained = true;
            }
        }

        if (drained)
        {
            _channel.Writer.TryComplete();
        }
    }

    private void Stop()
    {
        lock (_sync)
        {
            _isDraining = true;
        }

        _channel.Writer.TryComplete();
    }
}
