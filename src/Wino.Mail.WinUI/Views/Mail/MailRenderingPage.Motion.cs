using Microsoft.UI.Xaml.Media.Animation;
using Wino.Mail.WinUI.Helpers;

namespace Wino.Mail.WinUI.Views.Mail;

public sealed partial class MailRenderingPage
{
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

                MailOpenAnimation.Reveal(SubjectText, SenderContent, ReaderRecipientsPanel, ReaderAttachmentsPanel, MailRendererHost);
                LandSenderPicture();
                break;

            // A cached message replaces the previous one in place: first its sender picture, then its header texts.
            // The body is left alone, because it swaps without a flash only when nothing fades it.
            case nameof(ViewModel.CurrentMailItemDisplayInformation):
                LandSenderPicture();
                break;

            case nameof(ViewModel.CreationDate) when ViewModel.CreationDate != default:
                MailOpenAnimation.Reveal(SubjectText, SenderContent, ReaderRecipientsPanel);
                break;
        }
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
