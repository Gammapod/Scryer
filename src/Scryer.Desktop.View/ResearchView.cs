using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Media;
using Scryer;

namespace Scryer.Desktop.View;

public readonly record struct ResearchSelectionTicket(EditorialResearchNodeId Id, long Version);

// View-local state only: the host owns graph membership and revisions.
public sealed class ResearchViewState
{
    public EditorialResearchGraphSnapshot? Graph { get; private set; }
    public EditorialResearchNodeId? SelectedId { get; private set; }
    public bool SelectionExpired { get; private set; }
    public bool Stale { get; private set; }
    private long selectionVersion;

    public void Apply(EditorialResearchGraphSnapshot? graph)
    {
        Graph = graph;
        if (SelectedId is { } id && (graph is null || !graph.Nodes.Any(n => n.Id == id)))
        {
            SelectedId = null;
            SelectionExpired = true;
            selectionVersion++;
        }
    }

    public void Select(EditorialResearchNodeId id)
    {
        if (Graph is null || !Graph.Nodes.Any(n => n.Id == id)) return;
        if (SelectedId != id) selectionVersion++;
        SelectedId = id;
        SelectionExpired = false;
    }

    public void MarkStale() => Stale = true;

    public ResearchSelectionTicket? CaptureSelection() =>
        SelectedId is { } id ? new ResearchSelectionTicket(id, selectionVersion) : null;

    public bool IsCurrentSelection(ResearchSelectionTicket? ticket) =>
        ticket is { } value && SelectedId == value.Id && selectionVersion == value.Version;
}

public sealed class ResearchView : UserControl
{
    private readonly ResearchViewState state = new();
    private readonly TextBlock status = new() { TextWrapping = TextWrapping.Wrap };
    private readonly StackPanel list = new() { Spacing = 4 };
    private readonly StackPanel detail = new() { Spacing = 5 };
    private readonly TextBlock actionStatus = new() { TextWrapping = TextWrapping.Wrap, IsVisible = false };
    private readonly ResearchDiagram diagram;
    private readonly List<Button> actionLinks = [];
    private readonly Func<string, Task> askCitation;
    private readonly Func<EditorialOfferId, Task> selectOffer;
    private readonly Button closeButton = new() { Content = "Close research" };
    private readonly TextBlock heading = new() { Text = "◈  RESEARCH ASTERISM", FontWeight = FontWeight.Bold,
        TextWrapping = TextWrapping.Wrap };
    private readonly Border selectedEcho = new() { Padding = new Thickness(18, 9, 4, 9) };
    private readonly TextBlock selectedHeading = new() { Text = "◈  SELECTED ECHO", FontWeight = FontWeight.Bold };
    public Control SelectedEchoPanel => selectedEcho;
    private InquirySnapshot? snapshot;
    private InterfaceTheme theme;
    private bool actionsEnabled;
    private EditorialResearchGraphSnapshot? renderedGraph;
    private bool hasRendered;

    public ResearchView(Action close, Func<string, Task> askCitation,
        Func<EditorialOfferId, Task> selectOffer, InterfaceTheme theme, bool showClose = true)
    {
        this.askCitation = askCitation;
        this.selectOffer = selectOffer;
        this.theme = theme;
        diagram = new ResearchDiagram(SelectNode, SearchNode, theme);
        var header = new DockPanel { LastChildFill = true };
        closeButton.Click += (_, _) => close();
        closeButton.IsVisible = showClose;
        DockPanel.SetDock(closeButton, Dock.Right);
        header.Children.Add(closeButton);
        header.Children.Add(heading);
        var body = new DockPanel { LastChildFill = true, Margin = new Thickness(12, 6, 4, 12) };
        header.Margin = new Thickness(0, 0, 0, 5);
        DockPanel.SetDock(header, Dock.Top);
        body.Children.Add(header);
        DockPanel.SetDock(status, Dock.Top);
        body.Children.Add(status);
        var textList = new Expander { Header = "Select an article (text list)", Content = list, IsVisible = false };
        DockPanel.SetDock(textList, Dock.Top);
        body.Children.Add(textList);
        body.Children.Add(diagram);
        Content = body;
        var selectedLayout = new DockPanel { LastChildFill = true };
        selectedHeading.Margin = new Thickness(0, 0, 0, 6);
        DockPanel.SetDock(selectedHeading, Dock.Top);
        selectedLayout.Children.Add(selectedHeading);
        selectedLayout.Children.Add(new ScrollViewer
        {
            Content = new StackPanel { Spacing = 5, Children = { actionStatus, detail } },
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto
        });
        selectedEcho.Child = selectedLayout;
        ApplyTheme(theme);
        Refresh();
    }

    public void Apply(InquirySnapshot snapshot)
    {
        var previous = this.snapshot;
        this.snapshot = snapshot;
        var graph = snapshot.ResearchGraph;
        // Streaming responses publish many revisions without changing this projection.
        if (hasRendered && SameGraph(renderedGraph, graph) && SameSelectedDetails(previous, snapshot)) return;
        hasRendered = true;
        renderedGraph = graph;
        state.Apply(graph);
        if (state.SelectedId is null) SetActionMessage("");
        Refresh();
    }

    private bool SameSelectedDetails(InquirySnapshot? previous, InquirySnapshot current)
    {
        if (previous is null) return false;
        if (state.SelectedId is not { } id) return true;
        var node = state.Graph?.Nodes.FirstOrDefault(n => n.Id == id);
        if (node is null) return true;
        foreach (var offerId in node.OfferIds)
        {
            var oldOffers = previous.EditorialTurn?.OracleOffers.Where(o => o.Id == offerId).ToArray() ?? [];
            var newOffers = current.EditorialTurn?.OracleOffers.Where(o => o.Id == offerId).ToArray() ?? [];
            if (!oldOffers.SequenceEqual(newOffers)) return false;
        }
        return true;
    }

    public static bool SameGraph(EditorialResearchGraphSnapshot? a, EditorialResearchGraphSnapshot? b)
    {
        if (ReferenceEquals(a, b)) return true;
        if (a is null || b is null || a.Truncated != b.Truncated ||
            a.Nodes.Length != b.Nodes.Length || !a.Edges.SequenceEqual(b.Edges)) return false;
        for (var i = 0; i < a.Nodes.Length; i++)
        {
            var x = a.Nodes[i];
            var y = b.Nodes[i];
            if (x.Id != y.Id || x.Title != y.Title || x.Cited != y.Cited ||
                x.StartingResearch != y.StartingResearch || x.Suggested != y.Suggested ||
                x.CitationRecencyPackets != y.CitationRecencyPackets ||
                !x.OfferIds.SequenceEqual(y.OfferIds) || !x.ResolvedCitations.SequenceEqual(y.ResolvedCitations))
                return false;
        }
        return true;
    }

    public void MarkStale()
    {
        state.MarkStale();
        Refresh();
    }

    public void SetActionsEnabled(bool enabled)
    {
        actionsEnabled = enabled && !state.Stale;
        foreach (var link in actionLinks)
        {
            link.IsEnabled = actionsEnabled;
            link.Opacity = actionsEnabled ? 1.0 : 0.6;
        }
    }

    public void SetActionMessage(string message)
    {
        actionStatus.Text = message;
        actionStatus.IsVisible = state.SelectedId is not null && !string.IsNullOrEmpty(message);
    }

    public ResearchSelectionTicket? CaptureSelection() => state.CaptureSelection();

    public void SetActionMessageForSelection(string message, ResearchSelectionTicket? ticket)
    {
        if (state.IsCurrentSelection(ticket)) SetActionMessage(message);
    }

    private void SelectNode(EditorialResearchNodeId id)
    {
        if (state.SelectedId != id) SetActionMessage("");
        state.Select(id);
        diagram.Select(state.SelectedId);
        Refresh(false);
    }

    private async void SearchNode(EditorialResearchNodeId id)
    {
        if (!actionsEnabled || state.Stale || state.SelectedId != id) return;
        var node = state.Graph?.Nodes.FirstOrDefault(n => n.Id == id);
        if (node is null || string.IsNullOrWhiteSpace(node.Title)) return;
        await askCitation(ResearchNodePresentation.SearchInquiry(node.Title));
    }

    public void ApplyTheme(InterfaceTheme value)
    {
        theme = value;
        Background = theme.State;
        Foreground = theme.Text;
        FontFamily = theme.Font;
        heading.Foreground = theme.Accent;
        selectedHeading.Foreground = theme.Accent;
        selectedEcho.Background = theme.State;
        closeButton.Background = theme.Button;
        closeButton.Foreground = theme.Text;
        Refresh();
    }

    private void Refresh(bool rebuildList = true)
    {
        if (rebuildList) list.Children.Clear();
        detail.Children.Clear();
        actionLinks.Clear();
        actionStatus.IsVisible = state.SelectedId is not null && !string.IsNullOrEmpty(actionStatus.Text);
        var graph = state.Graph;
        status.Text = (state.Stale ? "Display stream ended; this research view is stale. " : "") +
            (graph is null ? "Research graph unavailable." :
             graph.Truncated ? "Graph truncated; some articles or relationships are omitted." :
             graph.Nodes.IsEmpty ? "No recent research or current offers." : "");
        status.IsVisible = !string.IsNullOrEmpty(status.Text);
        if (state.SelectedId is { } id && graph?.Nodes.FirstOrDefault(n => n.Id == id) is { } selected)
        {
            detail.Children.Add(new TextBlock { Text = selected.Title, FontWeight = FontWeight.Bold, TextWrapping = TextWrapping.Wrap });
            if (selected.Cited || selected.CitationRecencyPackets is not null)
                detail.Children.Add(new TextBlock { Text = ResearchNodePresentation.RecencyLabel(selected.CitationRecencyPackets),
                    TextWrapping = TextWrapping.Wrap });
            if (!selected.ResolvedCitations.IsDefaultOrEmpty || selected.Cited || selected.StartingResearch)
            {
                detail.Children.Add(new TextBlock { Text = "RECENT CITATIONS", FontWeight = FontWeight.Bold });
                var items = ResearchCitationPresentation.Items(selected);
                if (items.Count == 0)
                    detail.Children.Add(new TextBlock { Text = "Citation unavailable.", TextWrapping = TextWrapping.Wrap });
                foreach (var item in items)
                {
                    if (item.Citation is { } citation)
                    {
                        var link = EditorialResponsePresentation.CitationLink(citation, item.Text,
                            theme, actionsEnabled && !state.Stale, askCitation, bracketDisplay: false);
                        actionLinks.Add(link);
                        detail.Children.Add(link);
                    }
                    else
                        detail.Children.Add(new TextBlock { Text = item.Text, TextWrapping = TextWrapping.Wrap });
                }
            }
            if (!selected.OfferIds.IsDefaultOrEmpty)
            {
                detail.Children.Add(new TextBlock { Text = "CURRENT ORACLE OFFERS", FontWeight = FontWeight.Bold });
                foreach (var offerId in selected.OfferIds)
                {
                    var matches = snapshot?.EditorialTurn?.OracleOffers.Where(o => o.Id == offerId).ToArray() ?? [];
                    if (matches.Length != 1)
                    {
                        detail.Children.Add(new TextBlock { Text = "Offer unavailable.", TextWrapping = TextWrapping.Wrap });
                        continue;
                    }
                    var offer = matches[0];
                    if (string.IsNullOrWhiteSpace(offer.Inquiry))
                    {
                        detail.Children.Add(new TextBlock { Text = "Offer inquiry unavailable.", TextWrapping = TextWrapping.Wrap });
                        continue;
                    }
                    var number = snapshot!.EditorialTurn!.OracleOffers.IndexOf(offer) + 1;
                    var link = EditorialResponsePresentation.OracleLink(offer, number, theme,
                        actionsEnabled && !state.Stale, selectOffer, showInquiry: true);
                    actionLinks.Add(link);
                    detail.Children.Add(link);
                }
            }
        }
        else
            detail.Children.Add(new TextBlock
            {
                Text = "None Selected",
                TextWrapping = TextWrapping.Wrap
            });
        if (!rebuildList) return;
        diagram.Update(graph, state.SelectedId, theme);
        if (graph is null) return;
        for (var i = 0; i < graph.Nodes.Length; i++)
        {
            var node = graph.Nodes[i];
            var button = new Button
            {
                Content = new TextBlock { Text = $"{i + 1}. {node.Title} — {ResearchGraphWindow.StateLabel(node)}",
                    TextWrapping = TextWrapping.Wrap, Foreground = theme.Text },
                Foreground = theme.Text,
                Background = theme.Button,
                HorizontalContentAlignment = Avalonia.Layout.HorizontalAlignment.Left,
                HorizontalAlignment = Avalonia.Layout.HorizontalAlignment.Stretch
            };
            button.Click += (_, _) => SelectNode(node.Id);
            list.Children.Add(button);
        }
    }
}
