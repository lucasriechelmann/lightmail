using System.Windows;
using System.Windows.Input;
using LightMail.App.ViewModels;
using Wpf.Ui.Controls;

namespace LightMail.App.Views;

public partial class ComposeWindow : FluentWindow
{
    private readonly ComposeViewModel _viewModel;

    public ComposeWindow(ComposeViewModel viewModel)
    {
        InitializeComponent();
        _viewModel = viewModel;
        DataContext = _viewModel;

        _viewModel.SendSucceeded += (_, _) => Close();
    }

    private void OnCloseClick(object sender, RoutedEventArgs e) => Close();

    private void OnPreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter && Keyboard.Modifiers == ModifierKeys.Control)
        {
            if (_viewModel.SendCommand.CanExecute(null))
            {
                _viewModel.SendCommand.Execute(null);
            }

            e.Handled = true;
        }
        else if (e.Key == Key.Escape)
        {
            Close();
            e.Handled = true;
        }
    }
}
