using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Microsoft.Win32;
using TANKGManager.Core.Services;
using TANKGManager.Core.ViewModels;

namespace TANKGManager.App.Services;

/// <summary>
/// Implementação WPF para diálogos de seleção de arquivo, entrada de texto e confirmações.
/// </summary>
public sealed class WpfUserInteractionService : IUserInteractionService
{
    private const string AudioFileFilter =
        "Arquivos de Áudio (*.mp3;*.wav;*.flac)|*.mp3;*.wav;*.flac|MP3 (*.mp3)|*.mp3|WAV (*.wav)|*.wav|FLAC (*.flac)|*.flac";

    public string? PickAudioFileToImport()
    {
        var dialog = new OpenFileDialog
        {
            Title = "Importar Música",
            Filter = AudioFileFilter,
            Multiselect = false,
            CheckFileExists = true
        };

        return dialog.ShowDialog() == true ? dialog.FileName : null;
    }

    public string? PickAudioFileToRelink(string trackTitle)
    {
        var dialog = new OpenFileDialog
        {
            Title = $"Relocalizar arquivo: {trackTitle}",
            Filter = AudioFileFilter,
            Multiselect = false,
            CheckFileExists = true
        };

        return dialog.ShowDialog() == true ? dialog.FileName : null;
    }

    public string? PromptForText(string title, string message, string initialValue = "")
    {
        var dialog = CreateDarkDialog(title, 400, 185);

        var root = new StackPanel { Margin = new Thickness(18) };
        root.Children.Add(new TextBlock
        {
            Text = message,
            Foreground = Brushes.White,
            FontSize = 13,
            Margin = new Thickness(0, 0, 0, 10),
            TextWrapping = TextWrapping.Wrap
        });

        var textBox = new TextBox
        {
            Text = initialValue,
            Padding = new Thickness(8, 6, 8, 6),
            Background = new SolidColorBrush(Color.FromRgb(40, 40, 40)),
            Foreground = Brushes.White,
            CaretBrush = Brushes.White,
            BorderBrush = new SolidColorBrush(Color.FromRgb(70, 70, 70)),
            FontSize = 13
        };
        textBox.SelectAll();
        root.Children.Add(textBox);

        var buttons = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            HorizontalAlignment = HorizontalAlignment.Right,
            Margin = new Thickness(0, 16, 0, 0)
        };

        string? result = null;
        var cancelBtn = CreateDialogButton("Cancelar", isPrimary: false);
        cancelBtn.Click += (_, _) => dialog.Close();

        var okBtn = CreateDialogButton("Confirmar", isPrimary: true);
        okBtn.IsDefault = true;
        okBtn.Margin = new Thickness(8, 0, 0, 0);
        okBtn.Click += (_, _) =>
        {
            result = textBox.Text;
            dialog.DialogResult = true;
            dialog.Close();
        };

        buttons.Children.Add(cancelBtn);
        buttons.Children.Add(okBtn);
        root.Children.Add(buttons);

        dialog.Content = root;
        dialog.Loaded += (_, _) => textBox.Focus();
        return dialog.ShowDialog() == true ? result : null;
    }

    public SetlistItemViewModel? PickSetlist(IReadOnlyList<SetlistItemViewModel> setlists, string trackTitle)
    {
        var dialog = CreateDarkDialog("Adicionar à Setlist", 400, 220);

        var root = new StackPanel { Margin = new Thickness(18) };
        root.Children.Add(new TextBlock
        {
            Text = $"Escolha a Setlist para '{trackTitle}':",
            Foreground = Brushes.White,
            FontSize = 13,
            Margin = new Thickness(0, 0, 0, 10),
            TextWrapping = TextWrapping.Wrap
        });

        var combo = new ComboBox
        {
            ItemsSource = setlists,
            DisplayMemberPath = nameof(SetlistItemViewModel.Name),
            SelectedIndex = setlists.Count > 0 ? 0 : -1,
            Padding = new Thickness(8, 6, 8, 6),
            FontSize = 13
        };
        root.Children.Add(combo);

        var buttons = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            HorizontalAlignment = HorizontalAlignment.Right,
            Margin = new Thickness(0, 20, 0, 0)
        };

        SetlistItemViewModel? chosen = null;
        var cancelBtn = CreateDialogButton("Cancelar", isPrimary: false);
        cancelBtn.Click += (_, _) => dialog.Close();

        var okBtn = CreateDialogButton("Adicionar", isPrimary: true);
        okBtn.IsDefault = true;
        okBtn.Margin = new Thickness(8, 0, 0, 0);
        okBtn.Click += (_, _) =>
        {
            chosen = combo.SelectedItem as SetlistItemViewModel;
            dialog.DialogResult = true;
            dialog.Close();
        };

        buttons.Children.Add(cancelBtn);
        buttons.Children.Add(okBtn);
        root.Children.Add(buttons);

        dialog.Content = root;
        return dialog.ShowDialog() == true ? chosen : null;
    }

    public bool Confirm(string title, string message)
    {
        var result = MessageBox.Show(
            Application.Current.MainWindow,
            message,
            title,
            MessageBoxButton.YesNo,
            MessageBoxImage.Question);
        return result == MessageBoxResult.Yes;
    }

    public void ShowInfo(string title, string message)
    {
        MessageBox.Show(
            Application.Current.MainWindow,
            message,
            title,
            MessageBoxButton.OK,
            MessageBoxImage.Information);
    }

    public void ShowError(string title, string message)
    {
        MessageBox.Show(
            Application.Current.MainWindow,
            message,
            title,
            MessageBoxButton.OK,
            MessageBoxImage.Warning);
    }

    public (int Bank, int Position)? PromptForBankAndPosition(string title, string message, int initialBank = 1, int initialPosition = 1)
    {
        var dialog = CreateDarkDialog(title, 380, 260);

        var root = new StackPanel { Margin = new Thickness(18) };
        root.Children.Add(new TextBlock
        {
            Text = message,
            Foreground = Brushes.White,
            FontSize = 13,
            Margin = new Thickness(0, 0, 0, 16),
            TextWrapping = TextWrapping.Wrap
        });

        // Banco
        var bankPanel = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 0, 10) };
        bankPanel.Children.Add(new TextBlock
        {
            Text = "Banco (1-9):",
            Foreground = Brushes.White,
            FontSize = 13,
            VerticalAlignment = VerticalAlignment.Center,
            Width = 100
        });
        var bankBox = new TextBox
        {
            Text = initialBank.ToString(),
            Width = 60,
            Height = 28,
            Padding = new Thickness(6, 4, 6, 4),
            Background = new SolidColorBrush(Color.FromRgb(40, 40, 40)),
            Foreground = Brushes.White,
            CaretBrush = Brushes.White,
            BorderBrush = new SolidColorBrush(Color.FromRgb(70, 70, 70)),
            FontSize = 13,
            VerticalContentAlignment = VerticalAlignment.Center
        };
        bankPanel.Children.Add(bankBox);
        root.Children.Add(bankPanel);

        // Posição
        var posPanel = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 0, 10) };
        posPanel.Children.Add(new TextBlock
        {
            Text = "Posição (1-4 / A-D):",
            Foreground = Brushes.White,
            FontSize = 13,
            VerticalAlignment = VerticalAlignment.Center,
            Width = 100
        });
        var posBox = new TextBox
        {
            Text = initialPosition.ToString(),
            Width = 60,
            Height = 28,
            Padding = new Thickness(6, 4, 6, 4),
            Background = new SolidColorBrush(Color.FromRgb(40, 40, 40)),
            Foreground = Brushes.White,
            CaretBrush = Brushes.White,
            BorderBrush = new SolidColorBrush(Color.FromRgb(70, 70, 70)),
            FontSize = 13,
            VerticalContentAlignment = VerticalAlignment.Center
        };
        posPanel.Children.Add(posBox);
        root.Children.Add(posPanel);

        // Label dinâmico do PC calculado
        var pcLabel = new TextBlock
        {
            Text = $"Program Change: {CalculateProgramNumber(initialBank, initialPosition)}",
            Foreground = Brushes.LightGreen,
            FontSize = 12,
            FontWeight = FontWeights.SemiBold,
            Margin = new Thickness(0, 4, 0, 16)
        };
        root.Children.Add(pcLabel);

        // Atualizar label ao digitar
        void UpdatePcLabel(object? sender, TextChangedEventArgs e)
        {
            if (int.TryParse(bankBox.Text, out var b) && int.TryParse(posBox.Text, out var p))
            {
                b = Math.Clamp(b, 1, 9);
                p = Math.Clamp(p, 1, 4);
                pcLabel.Text = $"Program Change: {CalculateProgramNumber(b, p)}";
            }
        }
        bankBox.TextChanged += UpdatePcLabel;
        posBox.TextChanged += UpdatePcLabel;

        var buttons = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            HorizontalAlignment = HorizontalAlignment.Right,
            Margin = new Thickness(0, 8, 0, 0)
        };

        (int Bank, int Position)? result = null;
        var cancelBtn = CreateDialogButton("Cancelar", isPrimary: false);
        cancelBtn.Click += (_, _) => dialog.Close();

        var okBtn = CreateDialogButton("Confirmar", isPrimary: true);
        okBtn.IsDefault = true;
        okBtn.Margin = new Thickness(8, 0, 0, 0);
        okBtn.Click += (_, _) =>
        {
            if (int.TryParse(bankBox.Text, out var b) && int.TryParse(posBox.Text, out var p))
            {
                b = Math.Clamp(b, 1, 9);
                p = Math.Clamp(p, 1, 4);
                result = (b, p);
                dialog.DialogResult = true;
                dialog.Close();
            }
        };

        buttons.Children.Add(cancelBtn);
        buttons.Children.Add(okBtn);
        root.Children.Add(buttons);

        dialog.Content = root;
        dialog.Loaded += (_, _) => bankBox.Focus();
        return dialog.ShowDialog() == true ? result : null;
    }

    private static int CalculateProgramNumber(int bank, int position)
        => (bank - 1) * 4 + (position - 1);

    private static Window CreateDarkDialog(string title, double width, double height)
    {
        return new Window
        {
            Title = title,
            Width = width,
            Height = height,
            WindowStartupLocation = WindowStartupLocation.CenterOwner,
            Owner = Application.Current.MainWindow,
            ResizeMode = ResizeMode.NoResize,
            Background = new SolidColorBrush(Color.FromRgb(24, 24, 24)),
            Foreground = Brushes.White
        };
    }

    private static Button CreateDialogButton(string text, bool isPrimary)
    {
        return new Button
        {
            Content = text,
            Padding = new Thickness(14, 7, 14, 7),
            Background = isPrimary
                ? new SolidColorBrush(Color.FromRgb(29, 185, 84))
                : new SolidColorBrush(Color.FromRgb(50, 50, 50)),
            Foreground = Brushes.White,
            BorderThickness = new Thickness(0),
            Cursor = System.Windows.Input.Cursors.Hand
        };
    }
}
