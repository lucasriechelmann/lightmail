using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using LightMail.App.ViewModels;

namespace LightMail.App.Controls;

public partial class CommandPaletteOverlay : UserControl
{
    public CommandPaletteOverlay()
    {
        InitializeComponent();
        DataContextChanged += OnDataContextChanged;
    }

    private void OnDataContextChanged(object sender, DependencyPropertyChangedEventArgs e)
    {
        if (e.OldValue is CommandPaletteViewModel oldVm)
        {
            oldVm.PropertyChanged -= OnVmPropertyChanged;
        }

        if (e.NewValue is CommandPaletteViewModel newVm)
        {
            newVm.PropertyChanged += OnVmPropertyChanged;
        }
    }

    private void OnVmPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(CommandPaletteViewModel.IsOpen) &&
            sender is CommandPaletteViewModel { IsOpen: true })
        {
            Dispatcher.BeginInvoke(() =>
            {
                PaletteQueryBox.Focus();
                PaletteQueryBox.SelectAll();
            });
        }
    }

    private void OnQueryPreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (DataContext is not CommandPaletteViewModel vm)
        {
            return;
        }

        switch (e.Key)
        {
            case Key.Down:
                vm.MoveSelection(1);
                CommandsList.ScrollIntoView(vm.SelectedItem);
                e.Handled = true;
                break;

            case Key.Up:
                vm.MoveSelection(-1);
                CommandsList.ScrollIntoView(vm.SelectedItem);
                e.Handled = true;
                break;

            case Key.Enter:
                vm.ExecuteItem(vm.SelectedItem);
                e.Handled = true;
                break;

            case Key.Escape:
                vm.Close();
                e.Handled = true;
                break;
        }
    }

    private void OnCommandDoubleClick(object sender, MouseButtonEventArgs e)
    {
        if (DataContext is CommandPaletteViewModel vm && vm.SelectedItem is not null)
        {
            vm.ExecuteItem(vm.SelectedItem);
        }
    }

    private void OnBackdropMouseDown(object sender, MouseButtonEventArgs e)
    {
        if (DataContext is CommandPaletteViewModel vm)
        {
            vm.Close();
        }
    }

    private void OnCardMouseDown(object sender, MouseButtonEventArgs e) => e.Handled = true;
}
