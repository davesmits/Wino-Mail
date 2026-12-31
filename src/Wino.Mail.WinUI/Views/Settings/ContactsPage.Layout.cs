using System;
using Microsoft.UI.Dispatching;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Windows.UI.ViewManagement;
using Wino.Core.Domain.Enums;
using Wino.Mail.WinUI.Helpers;
using WinRT;

namespace Wino.Mail.WinUI.Views.Settings;

public sealed partial class ContactsPage
{
    /// <summary>From this width a list row has columns for the contact information and the categories.</summary>
    private const double MediumListMinWidth = 720;

    /// <summary>From this width a list row also has a column for the company.</summary>
    private const double WideListMinWidth = 1040;

    private readonly UISettings _uiSettings = new();
    private string _contactsLayoutState = string.Empty;
    private int _viewportFillCount = -1;

    private void ContactsListView_SizeChanged(object sender, SizeChangedEventArgs e)
    {
        if (ViewModel.ListLayout == ContactListLayout.List)
            ApplyContactsLayoutState();
        else
            FitContactsWrapPanel();

        FillContactsViewport();
    }

    private void ApplyContactsLayout()
    {
        if (!ApplyContactsLayoutState())
            return;

        // The new items panel exists only after a layout pass.
        ContactsListView.UpdateLayout();
        FitContactsWrapPanel();

        if (ViewModel.SelectedContact is { } selected && ViewModel.Contacts.Contains(selected))
            ContactsListView.ScrollIntoView(selected);

        _viewportFillCount = -1;
        FillContactsViewport();
    }

    private bool ApplyContactsLayoutState()
    {
        var state = ViewModel.ListLayout switch
        {
            ContactListLayout.Columns => "ColumnsState",
            ContactListLayout.Cards => "CardsState",
            _ => GetListState(ContactsListView.ActualWidth / _uiSettings.TextScaleFactor)
        };

        if (state == _contactsLayoutState || !VisualStateManager.GoToState(this, state, false))
            return false;

        _contactsLayoutState = state;
        return true;
    }

    private static string GetListState(double width)
        => width switch
        {
            >= WideListMinWidth => "WideListState",
            >= MediumListMinWidth => "MediumListState",
            _ => "NarrowListState"
        };

    /// <summary>
    /// ItemsWrapGrid gives every item one fixed size, so the width is shared out over as many
    /// columns as fit, and the height follows the text size of the system.
    /// </summary>
    [DynamicWindowsRuntimeCast(typeof(ItemsWrapGrid))]
    private void FitContactsWrapPanel()
    {
        if (ContactsListView.ItemsPanelRoot is not ItemsWrapGrid panel)
            return;

        var availableWidth = ContactsListView.ActualWidth - ContactsListView.Padding.Left - ContactsListView.Padding.Right;
        if (availableWidth <= 0)
            return;

        var textScale = _uiSettings.TextScaleFactor;
        var isCards = ViewModel.ListLayout == ContactListLayout.Cards;
        var minItemWidth = (isCards ? 248 : 250) * textScale;
        var columns = Math.Max(1, Math.Floor(availableWidth / minItemWidth));

        panel.ItemWidth = Math.Floor(availableWidth / columns);
        panel.ItemHeight = Math.Ceiling(isCards ? 140 + (88 * textScale) : 16 + (36 * textScale));
    }

    /// <summary>
    /// The list asks for more contacts when it is scrolled. Several contacts share a row in columns and cards, so one
    /// page can end above the bottom of the window, where there is nothing to scroll.
    /// </summary>
    private void FillContactsViewport()
        => DispatcherQueue.TryEnqueue(DispatcherQueuePriority.Low, () =>
        {
            if (IsPreparedForClose || !IsLoaded || ContactsListView.ItemsSource is null || ViewModel.IsLoading)
                return;

            // One attempt per loaded page, so a page that fails to load is not requested over and over.
            if (_viewportFillCount == ViewModel.Contacts.Count || !ViewModel.LoadMoreContactsCommand.CanExecute(null))
                return;

            var scrollViewer = WinoVisualTreeHelper.GetChildObject<ScrollViewer>(ContactsListView, string.Empty);
            if (scrollViewer is null || scrollViewer.ViewportHeight <= 0 || scrollViewer.ScrollableHeight > 0)
                return;

            _viewportFillCount = ViewModel.Contacts.Count;
            ViewModel.LoadMoreContactsCommand.Execute(null);
        });
}
