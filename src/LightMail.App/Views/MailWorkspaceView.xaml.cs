using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using LightMail.App.ViewModels;
using LightMail.Core.Models;
using LightMail.Core.Theming;

namespace LightMail.App.Views;

public partial class MailWorkspaceView : UserControl
{
    public MailWorkspaceView()
    {
        InitializeComponent();
        DataContextChanged += OnDataContextChanged;
    }

    private void OnMessageListSelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (DataContext is MailWorkspaceViewModel vm && sender is ListBox lb)
        {
            var selected = lb.SelectedItems.OfType<MailMessageItem>().ToList();
            vm.UpdateBulkSelection(selected);
        }
    }

    private void OnDataContextChanged(object sender, DependencyPropertyChangedEventArgs e)
    {
        if (e.OldValue is MailWorkspaceViewModel oldVm)
        {
            oldVm.PropertyChanged -= OnViewModelPropertyChanged;
        }

        if (e.NewValue is MailWorkspaceViewModel newVm)
        {
            newVm.PropertyChanged += OnViewModelPropertyChanged;
            ApplyReadingPanePosition(newVm.ReadingPanePosition);
        }
    }

    private void OnViewModelPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(MailWorkspaceViewModel.ReadingPanePosition) && sender is MailWorkspaceViewModel vm)
        {
            ApplyReadingPanePosition(vm.ReadingPanePosition);
        }
    }

    private void ApplyReadingPanePosition(ReadingPanePosition position)
    {
        switch (position)
        {
            case ReadingPanePosition.Bottom:
                ListColumn.Width = new GridLength(1, GridUnitType.Star);
                VerticalSplitterCol.Width = new GridLength(0);
                ReaderColumn.Width = new GridLength(0);
                TopRow.Height = new GridLength(1, GridUnitType.Star);
                BottomRow.Height = new GridLength(1.2, GridUnitType.Star);

                Grid.SetColumn(MessageListPane, 0);
                Grid.SetRow(MessageListPane, 0);
                Grid.SetColumnSpan(MessageListPane, 3);
                MessageListPane.Margin = new Thickness(0, 0, 0, 6);

                Grid.SetColumn(ReadingPane, 0);
                Grid.SetRow(ReadingPane, 2);
                Grid.SetColumnSpan(ReadingPane, 3);
                ReadingPane.Visibility = Visibility.Visible;

                VerticalSplitter.Visibility = Visibility.Collapsed;
                HorizontalSplitter.Visibility = Visibility.Visible;
                break;

            case ReadingPanePosition.Hidden:
                ListColumn.Width = new GridLength(1, GridUnitType.Star);
                VerticalSplitterCol.Width = new GridLength(0);
                ReaderColumn.Width = new GridLength(0);
                TopRow.Height = new GridLength(1, GridUnitType.Star);
                BottomRow.Height = new GridLength(0);

                Grid.SetColumn(MessageListPane, 0);
                Grid.SetRow(MessageListPane, 0);
                Grid.SetColumnSpan(MessageListPane, 3);
                MessageListPane.Margin = new Thickness(0);

                ReadingPane.Visibility = Visibility.Collapsed;
                VerticalSplitter.Visibility = Visibility.Collapsed;
                HorizontalSplitter.Visibility = Visibility.Collapsed;
                break;

            default: // Right
                ListColumn.Width = new GridLength(360);
                VerticalSplitterCol.Width = GridLength.Auto;
                ReaderColumn.Width = new GridLength(1, GridUnitType.Star);
                TopRow.Height = new GridLength(1, GridUnitType.Star);
                BottomRow.Height = new GridLength(0);

                Grid.SetColumn(MessageListPane, 0);
                Grid.SetRow(MessageListPane, 0);
                Grid.SetColumnSpan(MessageListPane, 1);
                MessageListPane.Margin = new Thickness(0, 0, 6, 0);

                Grid.SetColumn(ReadingPane, 2);
                Grid.SetRow(ReadingPane, 0);
                Grid.SetColumnSpan(ReadingPane, 1);
                ReadingPane.Visibility = Visibility.Visible;

                VerticalSplitter.Visibility = Visibility.Visible;
                HorizontalSplitter.Visibility = Visibility.Collapsed;
                break;
        }
    }
}
