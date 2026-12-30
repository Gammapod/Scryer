namespace Scryer.Editorial;

// A host supplies an explicitly selected instance bound to its approved provider
// and exact model. This interface does not discover, select or activate providers.
public interface IEditorialJsonProvider
{
    Task<string> GenerateAsync(EditorialWireRequest request, CancellationToken cancellationToken);
}

public interface IIncrementalEditorialJsonProvider : IEditorialJsonProvider
{
    // Callbacks are cumulative structured JSON, not player-facing answer text.
    Task<string> GenerateIncrementallyAsync(EditorialWireRequest request, Action<string> onText,
        CancellationToken cancellationToken);
}

// Shared deterministic request/response boundary. The host owns adapter lifetime,
// explicit selection/approval, lease and health checks across the complete turn.
public sealed class EditorialGuardedGeneration : IIncrementalEditorialGeneration, IEditorialSelectionIdentity
{
    private readonly Func<IEditorialJsonProvider?> selectedProvider;
    private readonly Action ensureHealthy;
    private readonly EditorialPolicy policy;
    private int recovery;

    public EditorialGuardedGeneration(Func<IEditorialJsonProvider?> selectedProvider,
        Action ensureHealthy, EditorialPolicy? policy = null)
    {
        this.selectedProvider = selectedProvider ?? throw new ArgumentNullException(nameof(selectedProvider));
        this.ensureHealthy = ensureHealthy ?? throw new ArgumentNullException(nameof(ensureHealthy));
        this.policy = policy ?? new();
        this.policy.Validate();
    }

    public bool RecoveryRequired => Volatile.Read(ref recovery) != 0;
    public string? SelectionIdentity => ReadSelection() is IEditorialSelectionIdentity identity
        ? identity.SelectionIdentity : null;

    public Task<SelectionProposal> SelectAsync(EditorialRequest request, CancellationToken cancellationToken) =>
        InvokeAsync(EditorialStage.Augury, request,
            json => EditorialJsonProtocol.ParseSelection(json, request, policy), cancellationToken);

    public Task<AnswerProposal> ComposeAsync(EditorialStage stage, EditorialRequest request, CancellationToken cancellationToken)
    {
        if (stage is not (EditorialStage.Scry or EditorialStage.Apocrypha or EditorialStage.Speculate or EditorialStage.NullReading))
            return Task.FromException<AnswerProposal>(new EditorialException(EditorialFailure.InvalidProposal));
        return InvokeAsync(stage, request,
            json => EditorialJsonProtocol.ParseAnswer(stage, json, request, policy), cancellationToken);
    }

    public async Task<AnswerProposal> ComposeIncrementallyAsync(EditorialStage stage, EditorialRequest request,
        Action<string> onText, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(onText);
        if (stage is not (EditorialStage.Scry or EditorialStage.Apocrypha or EditorialStage.Speculate or EditorialStage.NullReading))
            throw new EditorialException(EditorialFailure.InvalidProposal);
        var wire = EditorialJsonProtocol.CreateRequest(stage, request, policy);
        if (RecoveryRequired) throw new EditorialException(EditorialFailure.Recovery);
        CheckHealth();
        cancellationToken.ThrowIfCancellationRequested();
        var provider = ReadSelection() ?? throw new EditorialException(EditorialFailure.Provider);
        string json;
        try
        {
            // The transport callback is cumulative JSON; only decoded answer-text
            // fragments may cross the generation boundary.
            var decoder = new EditorialAnswerStreamDecoder(policy.MaxResponse);
            json = provider is IIncrementalEditorialJsonProvider incremental
                ? await incremental.GenerateIncrementallyAsync(wire, cumulative =>
                {
                    if (cancellationToken.IsCancellationRequested) return;
                    var fragment = decoder.Append(cumulative);
                    if (fragment.Length > 0) onText(fragment);
                }, cancellationToken).ConfigureAwait(false)
                : await provider.GenerateAsync(wire, cancellationToken).ConfigureAwait(false);
        }
        catch (EditorialException error)
        {
            if (error.Failure == EditorialFailure.Recovery) Interlocked.Exchange(ref recovery, 1);
            throw new EditorialException(error.Failure, error.DiagnosticCode, error.DiagnosticReference);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw new OperationCanceledException(cancellationToken);
        }
        catch (Exception)
        {
            throw new EditorialException(EditorialFailure.Provider, "provider_exception");
        }
        finally
        {
            CheckHealth();
            if (!ReferenceEquals(provider, ReadSelection()))
                throw new EditorialException(EditorialFailure.Provider);
        }
        cancellationToken.ThrowIfCancellationRequested();
        return EditorialJsonProtocol.ParseAnswer(stage, json, request, policy);
    }

    private async Task<T> InvokeAsync<T>(EditorialStage stage, EditorialRequest request,
        Func<string, T> parse, CancellationToken token)
    {
        // Validate/budget the complete request before consulting host/provider state.
        var wire = EditorialJsonProtocol.CreateRequest(stage, request, policy);
        if (RecoveryRequired) throw new EditorialException(EditorialFailure.Recovery);
        CheckHealth();
        token.ThrowIfCancellationRequested();
        var provider = ReadSelection() ?? throw new EditorialException(EditorialFailure.Provider);
        string json;
        try
        {
            json = await provider.GenerateAsync(wire, token).ConfigureAwait(false);
        }
        catch (EditorialException error)
        {
            if (error.Failure == EditorialFailure.Recovery) Interlocked.Exchange(ref recovery, 1);
            throw new EditorialException(Enum.IsDefined(error.Failure) ? error.Failure : EditorialFailure.Provider,
                error.DiagnosticCode, error.DiagnosticReference);
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested)
        {
            throw new OperationCanceledException(token);
        }
        catch (Exception)
        {
            // Never retain raw provider exceptions or response text in failures.
            throw new EditorialException(EditorialFailure.Provider, "provider_exception");
        }
        finally
        {
            // Must run AFTER awaited work, including synchronous/asynchronous errors
            // and cancellation. Ambiguous health takes priority over those outcomes.
            CheckHealth();
            if (!ReferenceEquals(provider, ReadSelection()))
                throw new EditorialException(EditorialFailure.Provider);
        }
        token.ThrowIfCancellationRequested(); // Discard a late, otherwise valid reply.
        return parse(json);
    }

    private void CheckHealth()
    {
        try { ensureHealthy(); }
        catch (Exception) { Interlocked.Exchange(ref recovery, 1); }
        if (RecoveryRequired) throw new EditorialException(EditorialFailure.Recovery);
    }

    private IEditorialJsonProvider? ReadSelection()
    {
        try { return selectedProvider(); }
        catch (Exception) { throw new EditorialException(EditorialFailure.Provider); }
    }
}
