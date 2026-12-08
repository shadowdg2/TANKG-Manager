using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Microsoft.Win32;
using TANKGManager.Core.Services;
using TANKGManager.Core.Utils;
using TANKGManager.Core.ViewModels;
using TANKGManager.Core.Localization;

namespace TANKGManager.App.Services;

/// <summary>
/// Implementação WPF para diálogos de seleção de arquivo, entrada de texto e confirmações.
/// Os diálogos se ajustam ao conteúdo (SizeToContent) e usam os estilos globais do app
/// (campos pretos com texto branco e cor de destaque configurável).
/// </summary>
public sealed class WpfUserInteractionService : IUserInteractionService
{
    private static string AudioFileFilter =>
        Loc.T("Dlg_AudioFiles") + " (*.mp3;*.wav;*.flac)|*.mp3;*.wav;*.flac|MP3 (*.mp3)|*.mp3|WAV (*.wav)|*.wav|FLAC (*.flac)|*.flac";

    private const double FieldHeight = 30;
    private const double DialogFontSize = 13;

    public IReadOnlyList<string> PickAudioFilesToImport()
    {
        // Multiselect: Ctrl+clique / Shift+clique / Ctrl+A escolhem várias músicas de uma vez.
        var dialog = new OpenFileDialog
        {
            Title = Loc.T("Dlg_ImportTitle"),
            Filter = AudioFileFilter,
            Multiselect = true,
            CheckFileExists = true
        };

        return dialog.ShowDialog() == true ? dialog.FileNames : [];
    }

    public string? PickAudioFileToRelink(string trackTitle)
    {
        var dialog = new OpenFileDialog
        {
            Title = Loc.T("Dlg_RelocateTitle", trackTitle),
            Filter = AudioFileFilter,
            Multiselect = false,
            CheckFileExists = true
        };

        return dialog.ShowDialog() == true ? dialog.FileName : null;
    }

    private static string BackingFileFilter =>
        Loc.T("Dlg_AudioFiles") + " (*.mp3;*.m4a;*.wav;*.flac;*.webm;*.opus)|*.mp3;*.m4a;*.wav;*.flac;*.webm;*.opus" +
        "|MP3 (*.mp3)|*.mp3|M4A (*.m4a)|*.m4a|WAV (*.wav)|*.wav|FLAC (*.flac)|*.flac";

    public string? PickBackingTrackFile(string trackTitle)
    {
        var dialog = new OpenFileDialog
        {
            Title = Loc.T("Dlg_BackingPickTitle", trackTitle),
            Filter = BackingFileFilter,
            Multiselect = false,
            CheckFileExists = true
        };

        return dialog.ShowDialog() == true ? dialog.FileName : null;
    }

    public BackingTrackAction AskBackingTrackAction(string trackTitle, string currentFileName, bool isOffline)
    {
        var dialog = CreateDarkDialog(Loc.T("Dlg_BackingTitle", trackTitle), minWidth: 420);
        var root = CreateRoot();
        root.Children.Add(CreateMessage(Loc.T(isOffline ? "Dlg_BackingCurrentOffline" : "Dlg_BackingCurrent", currentFileName)));

        var result = BackingTrackAction.Cancel;
        var buttons = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            HorizontalAlignment = HorizontalAlignment.Right,
            Margin = new Thickness(0, 20, 0, 0)
        };

        var cancelBtn = CreateDialogButton(Loc.T("Common_Cancel"), isPrimary: false);
        cancelBtn.IsCancel = true;
        cancelBtn.Click += (_, _) => dialog.Close();

        var removeBtn = CreateDialogButton(Loc.T("Dlg_BackingRemove"), isPrimary: false);
        removeBtn.Margin = new Thickness(8, 0, 0, 0);
        removeBtn.Click += (_, _) =>
        {
            result = BackingTrackAction.Remove;
            dialog.Close();
        };

        var changeBtn = CreateDialogButton(Loc.T(isOffline ? "Dlg_BackingRelocate" : "Dlg_BackingChange"), isPrimary: true);
        changeBtn.IsDefault = true;
        changeBtn.Margin = new Thickness(8, 0, 0, 0);
        changeBtn.Click += (_, _) =>
        {
            result = BackingTrackAction.ChangeFile;
            dialog.Close();
        };

        buttons.Children.Add(cancelBtn);
        buttons.Children.Add(removeBtn);
        buttons.Children.Add(changeBtn);
        root.Children.Add(buttons);

        dialog.Content = root;
        dialog.ShowDialog();
        return result;
    }

    public string? PromptForText(string title, string message, string initialValue = "")
    {
        var dialog = CreateDarkDialog(title, minWidth: 400);
        var root = CreateRoot();
        root.Children.Add(CreateMessage(message));

        var textBox = new TextBox
        {
            Text = initialValue,
            Height = FieldHeight,
            Padding = new Thickness(8, 0, 8, 0),
            FontSize = DialogFontSize
        };
        textBox.SelectAll();
        root.Children.Add(textBox);

        string? result = null;
        root.Children.Add(CreateButtonRow(dialog, Loc.T("Common_Confirm"), () =>
        {
            result = textBox.Text;
            return true;
        }));

        dialog.Content = root;
        dialog.Loaded += (_, _) => textBox.Focus();
        return dialog.ShowDialog() == true ? result : null;
    }

    public SetlistItemViewModel? PickSetlist(IReadOnlyList<SetlistItemViewModel> setlists, string trackTitle)
    {
        var dialog = CreateDarkDialog(Loc.T("Dlg_AddToSetlistTitle"), minWidth: 400);
        var root = CreateRoot();
        root.Children.Add(CreateMessage(Loc.T("Dlg_ChooseSetlist", trackTitle)));

        var combo = new ComboBox
        {
            ItemsSource = setlists,
            DisplayMemberPath = nameof(SetlistItemViewModel.Name),
            SelectedIndex = setlists.Count > 0 ? 0 : -1,
            Height = FieldHeight,
            FontSize = DialogFontSize
        };
        root.Children.Add(combo);

        SetlistItemViewModel? chosen = null;
        root.Children.Add(CreateButtonRow(dialog, Loc.T("Common_Add"), () =>
        {
            chosen = combo.SelectedItem as SetlistItemViewModel;
            return true;
        }));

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
        var dialog = CreateDarkDialog(title, minWidth: 400);
        var root = CreateRoot();
        root.Children.Add(CreateMessage(message));

        // Grade de 2 colunas: rótulos com largura automática, campos alinhados.
        var grid = new Grid { Margin = new Thickness(0, 4, 0, 0) };
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

        var bankCombo = new ComboBox
        {
            ItemsSource = Enumerable.Range(1, 9).ToList(),
            SelectedItem = Math.Clamp(initialBank, 1, 9),
            Width = 90,
            Height = FieldHeight,
            FontSize = DialogFontSize,
            HorizontalAlignment = HorizontalAlignment.Left,
            Margin = new Thickness(0, 0, 0, 10)
        };

        var positions = Enumerable.Range(1, 4)
            .Select(p => new PresetPositionOption(p, $"{(char)('A' + p - 1)}  ({p})"))
            .ToList();
        var positionCombo = new ComboBox
        {
            ItemsSource = positions,
            DisplayMemberPath = nameof(PresetPositionOption.Label),
            SelectedValuePath = nameof(PresetPositionOption.Value),
            SelectedValue = Math.Clamp(initialPosition, 1, 4),
            Width = 90,
            Height = FieldHeight,
            FontSize = DialogFontSize,
            HorizontalAlignment = HorizontalAlignment.Left
        };

        AddLabeledField(grid, 0, Loc.T("Dlg_BankField"), bankCombo);
        AddLabeledField(grid, 1, Loc.T("Dlg_PositionField"), positionCombo);
        root.Children.Add(grid);

        // Resumo dinâmico: código curto + Program Change
        var pcLabel = new TextBlock
        {
            FontSize = 12.5,
            FontWeight = FontWeights.SemiBold,
            Margin = new Thickness(0, 14, 0, 0)
        };
        pcLabel.SetResourceReference(TextBlock.ForegroundProperty, "AccentBrush");
        root.Children.Add(pcLabel);

        int SelectedBank() => bankCombo.SelectedItem is int b ? b : 1;
        int SelectedPosition() => positionCombo.SelectedValue is int p ? p : 1;
        void UpdateSummary() =>
            pcLabel.Text = Loc.T("Dlg_PresetSummary", TimelineMath.FormatPresetCode(SelectedBank(), SelectedPosition()), (SelectedBank() - 1) * 4 + (SelectedPosition() - 1));

        bankCombo.SelectionChanged += (_, _) => UpdateSummary();
        positionCombo.SelectionChanged += (_, _) => UpdateSummary();
        UpdateSummary();

        (int Bank, int Position)? result = null;
        root.Children.Add(CreateButtonRow(dialog, Loc.T("Common_Confirm"), () =>
        {
            result = (SelectedBank(), SelectedPosition());
            return true;
        }));

        dialog.Content = root;
        dialog.Loaded += (_, _) => bankCombo.Focus();
        return dialog.ShowDialog() == true ? result : null;
    }

    #region Construção dos diálogos

    private static void AddLabeledField(Grid grid, int row, string label, FrameworkElement field)
    {
        var text = new TextBlock
        {
            Text = label,
            Foreground = Brushes.White,
            FontSize = DialogFontSize,
            VerticalAlignment = VerticalAlignment.Top,
            Margin = new Thickness(0, 6, 16, 0)
        };
        Grid.SetRow(text, row);
        Grid.SetColumn(text, 0);
        Grid.SetRow(field, row);
        Grid.SetColumn(field, 1);
        grid.Children.Add(text);
        grid.Children.Add(field);
    }

    private static StackPanel CreateRoot() => new() { Margin = new Thickness(20, 18, 20, 18) };

    private static TextBlock CreateMessage(string message) => new()
    {
        Text = message,
        Foreground = Brushes.White,
        FontSize = DialogFontSize,
        Margin = new Thickness(0, 0, 0, 14),
        TextWrapping = TextWrapping.Wrap,
        MaxWidth = 460
    };

    /// <summary>
    /// Linha de botões Cancelar / Confirmar. <paramref name="onConfirm"/> devolve true para fechar.
    /// </summary>
    private static StackPanel CreateButtonRow(Window dialog, string confirmText, Func<bool> onConfirm)
    {
        var buttons = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            HorizontalAlignment = HorizontalAlignment.Right,
            Margin = new Thickness(0, 20, 0, 0)
        };

        var cancelBtn = CreateDialogButton(Loc.T("Common_Cancel"), isPrimary: false);
        cancelBtn.IsCancel = true;
        cancelBtn.Click += (_, _) => dialog.Close();

        var okBtn = CreateDialogButton(confirmText, isPrimary: true);
        okBtn.IsDefault = true;
        okBtn.Margin = new Thickness(8, 0, 0, 0);
        okBtn.Click += (_, _) =>
        {
            if (!onConfirm()) return;
            dialog.DialogResult = true;
            dialog.Close();
        };

        buttons.Children.Add(cancelBtn);
        buttons.Children.Add(okBtn);
        return buttons;
    }

    private static Window CreateDarkDialog(string title, double minWidth)
    {
        return new Window
        {
            Title = title,
            MinWidth = minWidth,
            SizeToContent = SizeToContent.WidthAndHeight,
            WindowStartupLocation = WindowStartupLocation.CenterOwner,
            Owner = Application.Current.MainWindow,
            ResizeMode = ResizeMode.NoResize,
            ShowInTaskbar = false,
            Background = new SolidColorBrush(Color.FromRgb(24, 24, 24)),
            Foreground = Brushes.White
        };
    }

    private static Button CreateDialogButton(string text, bool isPrimary)
    {
        var button = new Button
        {
            Content = text,
            MinWidth = 96,
            Height = 32,
            Padding = new Thickness(14, 0, 14, 0),
            FontSize = DialogFontSize
        };
        button.SetResourceReference(FrameworkElement.StyleProperty, isPrimary ? "PrimaryButtonStyle" : "ActionButtonStyle");
        return button;
    }

    #endregion
}
