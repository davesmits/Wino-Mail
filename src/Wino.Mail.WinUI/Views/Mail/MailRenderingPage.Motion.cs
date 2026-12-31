using Microsoft.UI.Xaml.Media.Animation;
using Wino.Mail.WinUI.Helpers;

namespace Wino.Mail.WinUI.Views.Mail;

public sealed partial class MailRenderingPage
{
    private bool _isBodyReplaced;
    private int _bodyFadeVersion;

    public ConnectedAnimation? PrepareReturnAnimation() => MailOpenAnimation.PrepareReturn(ContactImage);

    private void AnimateContentChange(string? propertyName)
    {
        if (!DispatcherQueue.HasThreadAccess ||
            ViewModel.IsLoadingMailContent ||
            ViewModel.CurrentMailItemDisplayInformation is null)
            return;

        switch (propertyName)
        {
            case nameof(ViewModel.IsLoadingMailContent):
                if (_currentMailItem is not { } opened || !MailOpenAnimation.HasPendingOpen(opened.StableId))
                    MailOpenAnimation.Reveal(ContactImage);

                MailOpenAnimation.Reveal(SubjectText, SenderContent, ReaderRecipientsPanel, ReaderAttachmentsPanel, _mailView);
                LandSenderPicture();
                break;

            // A cached message replaces the previous one in place: first its sender picture, then its header texts.
            // The body follows on its own, once the renderer has drawn it.
            case nameof(ViewModel.CurrentMailItemDisplayInformation):
                LandSenderPicture();
                break;

            case nameof(ViewModel.CreationDate) when ViewModel.CreationDate != default:
                MailOpenAnimation.Reveal(SubjectText, SenderContent, ReaderRecipientsPanel);
                break;
        }
    }

    /// <summary>
    /// Fades the previous message out while the next one is drawn. Null when the body stays as it is: the same
    /// message is rendered again, the loading placeholder covers it, or messages are switched quickly.
    /// </summary>
    /// <remarks>
    /// Only the mail view fades. Its host keeps the opaque fill in the reader's own theme, so neither the pane
    /// behind it nor the other theme shows through between two messages.
    /// </remarks>
    private int? BeginBodyChange()
    {
        var isReplaced = _isBodyReplaced;
        _isBodyReplaced = false;

        if (!isReplaced || ViewModel.IsLoadingMailContent || !MailOpenAnimation.IsEnabled || MailOpenAnimation.IsQuickSwitch)
            return null;

        MailOpenAnimation.FadeOut(_mailView);
        return ++_bodyFadeVersion;
    }

    // Must run for every started change, also a failed or canceled one, or the body stays invisible.
    private void EndBodyChange(int? version)
    {
        if (version is { } started && started == _bodyFadeVersion)
            MailOpenAnimation.FadeIn(_mailView);
    }

    // Queued so the picture's own bindings have run: it is still collapsed while this change is being announced.
    private void LandSenderPicture()
    {
        if (_currentMailItem is not { } mailItem)
            return;

        var mailId = mailItem.StableId;
        DispatcherQueue.TryEnqueue(() => MailOpenAnimation.StartOpen(mailId, ContactImage));
    }
}
