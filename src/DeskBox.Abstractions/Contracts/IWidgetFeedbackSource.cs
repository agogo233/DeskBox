using DeskBox.Models;

namespace DeskBox.Contracts;

public sealed class WidgetFeedbackRequestedEventArgs(
    WidgetFeedbackRequest request) : EventArgs
{
    public WidgetFeedbackRequest Request { get; } = request;

    /// <summary>Whether the host already presented the feedback inside its own surface.</summary>
    public bool PresentedInline { get; init; }
}

public interface IWidgetFeedbackSource
{
    event EventHandler<WidgetFeedbackRequestedEventArgs>? FeedbackRequested;
}
