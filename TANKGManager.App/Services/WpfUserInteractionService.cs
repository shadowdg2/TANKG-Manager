using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Data;
using System.Windows.Media;
using Microsoft.Win32;
using TANKGManager.Core.Models;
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

    public bool EditBpm(string title, BpmEditorViewModel editor)
    {
        ArgumentNullException.ThrowIfNull(editor);

        var dialog = CreateDarkDialog(title, minWidth: 460);
        dialog.DataContext = editor;
        var root = CreateRoot();
        root.Children.Add(CreateMessage(Loc.T("Dlg_BpmPrompt")));

        // Linha do BPM: campo + Detectar + ½ + ×2 + Limpar
        var row = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 0, 8) };
        var bpmBox = new TextBox
        {
            Width = 90,
            Height = 30,
            FontSize = DialogFontSize,
            VerticalContentAlignment = VerticalAlignment.Center
        };
        bpmBox.SetBinding(TextBox.TextProperty, new Binding(nameof(BpmEditorViewModel.BpmText))
        {
            Mode = BindingMode.TwoWay,
            UpdateSourceTrigger = UpdateSourceTrigger.PropertyChanged
        });
        row.Children.Add(bpmBox);
        row.Children.Add(new TextBlock { Text = "BPM", FontSize = DialogFontSize, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(8, 0, 14, 0) });
        row.Children.Add(CreateCommandButton(Loc.T("Bpm_Detect"), editor.DetectCommand, Loc.T("Tip_BpmDetect"), isPrimary: true));
        row.Children.Add(CreateCommandButton("½", editor.HalveCommand, Loc.T("Tip_BpmHalve")));
        row.Children.Add(CreateCommandButton("×2", editor.DoubleCommand, Loc.T("Tip_BpmDouble")));
        row.Children.Add(CreateCommandButton(Loc.T("Bpm_Clear"), editor.ClearCommand, Loc.T("Tip_BpmClear")));
        root.Children.Add(row);

        var progress = new ProgressBar { Height = 4, Minimum = 0, Maximum = 1, Margin = new Thickness(0, 0, 0, 6) };
        progress.SetBinding(RangeBase.ValueProperty, new Binding(nameof(BpmEditorViewModel.DetectionProgress)) { Mode = BindingMode.OneWay });
        progress.SetBinding(UIElement.VisibilityProperty, new Binding(nameof(BpmEditorViewModel.IsDetecting)) { Converter = new BooleanToVisibilityConverter() });
        progress.SetResourceReference(Control.ForegroundProperty, "AccentBrush");
        progress.SetResourceReference(Control.BackgroundProperty, "ControlBackgroundBrush");
        progress.BorderThickness = new Thickness(0);
        root.Children.Add(progress);

        root.Children.Add(CreateBoundHint(nameof(BpmEditorViewModel.Message)));
        root.Children.Add(CreateBoundHint(nameof(BpmEditorViewModel.BarDurationDisplay)));

        // Contagem desta música
        var countInLabel = new TextBlock { Text = Loc.T("CountIn_TrackLabel"), FontSize = DialogFontSize, Margin = new Thickness(0, 10, 0, 6) };
        root.Children.Add(countInLabel);
        var countIn = new ComboBox
        {
            ItemsSource = editor.CountInModeOptions,
            DisplayMemberPath = nameof(CountInModeOption.DisplayName),
            SelectedValuePath = nameof(CountInModeOption.Mode),
            Width = 260,
            Height = 28,
            HorizontalAlignment = HorizontalAlignment.Left
        };
        countIn.SetBinding(Selector.SelectedValueProperty, new Binding(nameof(BpmEditorViewModel.CountInMode)) { Mode = BindingMode.TwoWay });
        root.Children.Add(countIn);
        root.Children.Add(CreateHint(Loc.T("CountIn_TrackHelp")));

        root.Children.Add(CreateButtonRow(dialog, Loc.T("Common_Confirm"), () =>
        {
            if (editor.IsValid) return true;
            ShowError(Loc.T("Bpm_Label"), Loc.T("Bpm_OutOfRange", CountIn.MinBpm, CountIn.MaxBpm));
            return false;
        }));

        dialog.Content = root;
        dialog.Loaded += (_, _) => { bpmBox.Focus(); bpmBox.SelectAll(); };
        dialog.Closed += (_, _) => editor.CancelDetection();
        return dialog.ShowDialog() == true;
    }

    private static Button CreateCommandButton(string text, System.Windows.Input.ICommand command, string toolTip, bool isPrimary = false)
    {
        var button = CreateDialogButton(text, isPrimary);
        button.MinWidth = 0;
        button.Height = 30;
        button.Margin = new Thickness(0, 0, 6, 0);
        button.Command = command;
        button.ToolTip = toolTip;
        return button;
    }

    /// <summary>Texto pequeno e discreto ligado a uma propriedade do editor (some quando vazio).</summary>
    private static TextBlock CreateBoundHint(string path)
    {
        var hint = CreateHint(string.Empty);
        hint.SetBinding(TextBlock.TextProperty, new Binding(path) { Mode = BindingMode.OneWay });
        return hint;
    }

    private static TextBlock CreateHint(string text)
    {
        var hint = new TextBlock
        {
            Text = text,
            FontSize = 11.5,
            TextWrapping = TextWrapping.Wrap,
            MaxWidth = 460,
            Margin = new Thickness(0, 2, 0, 2),
            HorizontalAlignment = HorizontalAlignment.Left
        };
        hint.SetResourceReference(TextBlock.ForegroundProperty, "TextSecondaryBrush");
        return hint;
    }

    public TuningChoice? PromptForTuning(string title, string message, string? currentTuning, IReadOnlyList<string> suggestions)
    {
        var dialog = CreateDarkDialog(title, minWidth: 440);
        var root = CreateRoot();
        root.Children.Add(CreateMessage(message));

        // Primeiro a categoria, depois a afinação: listas curtas em vez de uma lista enorme.
        // Só caixas de seleção comuns (a caixa editável não mostra o texto no tema escuro).
        var categories = GuitarTuning.Groups
            .Select(g => new TuningCategoryOption(g, Loc.T(g.NameKey)))
            .Append(new TuningCategoryOption(null, Loc.T("Tuning_GroupCustom")))
            .ToList();

        var categoryCombo = new ComboBox
        {
            ItemsSource = categories,
            DisplayMemberPath = nameof(TuningCategoryOption.Name),
            Width = 240,
            Height = FieldHeight,
            FontSize = DialogFontSize,
            HorizontalAlignment = HorizontalAlignment.Left,
            Margin = new Thickness(0, 0, 0, 10)
        };

        var tuningCombo = new ComboBox
        {
            Width = 240,
            Height = FieldHeight,
            FontSize = DialogFontSize,
            HorizontalAlignment = HorizontalAlignment.Left
        };

        // Personalizada: nome livre (aparece ao lado do título da música) e as já usadas.
        var customBox = new TextBox
        {
            Width = 240,
            Height = FieldHeight,
            Padding = new Thickness(8, 0, 8, 0),
            FontSize = DialogFontSize,
            MaxLength = GuitarTuning.MaxLength,
            HorizontalAlignment = HorizontalAlignment.Left,
            VerticalContentAlignment = VerticalAlignment.Center
        };
        var usedCustom = suggestions.Where(t => !GuitarTuning.IsPreset(t)).ToList();
        var usedCombo = new ComboBox
        {
            ItemsSource = usedCustom,
            Width = 240,
            Height = FieldHeight,
            FontSize = DialogFontSize,
            HorizontalAlignment = HorizontalAlignment.Left,
            Margin = new Thickness(0, 10, 0, 0),
            ToolTip = Loc.T("Tip_TuningUsedCustom"),
            Visibility = usedCustom.Count > 0 ? Visibility.Visible : Visibility.Collapsed
        };
        usedCombo.SelectionChanged += (_, _) =>
        {
            if (usedCombo.SelectedItem is string used) customBox.Text = used;
        };
        var customPanel = new StackPanel();
        customPanel.Children.Add(customBox);
        customPanel.Children.Add(usedCombo);

        var grid = new Grid { Margin = new Thickness(0, 4, 0, 0) };
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        AddLabeledField(grid, 0, Loc.T("Tuning_CategoryField"), categoryCombo);
        AddLabeledField(grid, 1, Loc.T("Tuning_Label"), tuningCombo);
        var customLabelRow = 2;
        AddLabeledField(grid, customLabelRow, Loc.T("Tuning_CustomField"), customPanel);
        root.Children.Add(grid);

        void ShowCategory()
        {
            var category = categoryCombo.SelectedItem as TuningCategoryOption;
            var isCustom = category?.Group is null;
            tuningCombo.ItemsSource = category?.Group?.Tunings;
            foreach (UIElement child in grid.Children)
            {
                var row = Grid.GetRow(child);
                if (row == 1) child.Visibility = isCustom ? Visibility.Collapsed : Visibility.Visible;
                if (row == customLabelRow) child.Visibility = isCustom ? Visibility.Visible : Visibility.Collapsed;
            }
        }
        categoryCombo.SelectionChanged += (_, _) => ShowCategory();

        // Abre na categoria da afinação atual (e já selecionada).
        var currentGroup = GuitarTuning.FindGroup(currentTuning);
        if (currentGroup is not null)
        {
            categoryCombo.SelectedItem = categories.First(c => c.Group == currentGroup);
            tuningCombo.SelectedItem = GuitarTuning.Normalize(currentTuning);
        }
        else if (!string.IsNullOrWhiteSpace(currentTuning))
        {
            categoryCombo.SelectedItem = categories[^1];
            customBox.Text = currentTuning;
        }
        else
        {
            categoryCombo.SelectedIndex = 0;
        }
        ShowCategory();

        TuningChoice? result = null;
        var buttons = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            HorizontalAlignment = HorizontalAlignment.Right,
            Margin = new Thickness(0, 20, 0, 0)
        };

        var cancelBtn = CreateDialogButton(Loc.T("Common_Cancel"), isPrimary: false);
        cancelBtn.IsCancel = true;
        cancelBtn.Click += (_, _) => dialog.Close();

        var clearBtn = CreateDialogButton(Loc.T("Dlg_TuningClear"), isPrimary: false);
        clearBtn.Margin = new Thickness(8, 0, 0, 0);
        clearBtn.Click += (_, _) =>
        {
            result = new TuningChoice(null);
            dialog.Close();
        };

        var okBtn = CreateDialogButton(Loc.T("Common_Confirm"), isPrimary: true);
        okBtn.IsDefault = true;
        okBtn.Margin = new Thickness(8, 0, 0, 0);
        okBtn.Click += (_, _) =>
        {
            var isCustom = (categoryCombo.SelectedItem as TuningCategoryOption)?.Group is null;
            var chosen = isCustom ? customBox.Text : tuningCombo.SelectedItem as string;
            if (string.IsNullOrWhiteSpace(chosen)) return; // nada escolhido: use "Sem afinação"
            result = new TuningChoice(chosen);
            dialog.Close();
        };

        buttons.Children.Add(cancelBtn);
        buttons.Children.Add(clearBtn);
        buttons.Children.Add(okBtn);
        root.Children.Add(buttons);

        dialog.Content = root;
        dialog.Loaded += (_, _) => categoryCombo.Focus();
        dialog.ShowDialog();
        return result;
    }

    private sealed record TuningCategoryOption(TuningGroup? Group, string Name);

    public int? PromptForChoice(string title, string message, IReadOnlyList<string> options, int selectedIndex)
    {
        ArgumentNullException.ThrowIfNull(options);
        var dialog = CreateDarkDialog(title, minWidth: 420);
        var root = CreateRoot();
        root.Children.Add(CreateMessage(message));

        // Caixa de seleção comum (a editável não mostra o texto no tema escuro).
        var combo = new ComboBox
        {
            ItemsSource = options,
            SelectedIndex = options.Count == 0 ? -1 : Math.Clamp(selectedIndex, 0, options.Count - 1),
            Height = FieldHeight,
            FontSize = DialogFontSize,
            MinWidth = 260,
            HorizontalAlignment = HorizontalAlignment.Left
        };
        root.Children.Add(combo);

        int? result = null;
        root.Children.Add(CreateButtonRow(dialog, Loc.T("Common_Confirm"), () =>
        {
            if (combo.SelectedIndex < 0) return false;
            result = combo.SelectedIndex;
            return true;
        }));

        dialog.Content = root;
        dialog.Loaded += (_, _) => combo.Focus();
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

    // Mensagens e confirmações: diálogos no tema do app (no lugar da MessageBox do Windows).
    public bool Confirm(string title, string message) =>
        ShowMessageDialog(title, message, Loc.T("Common_Yes"), Loc.T("Common_No"));

    public void ShowInfo(string title, string message) =>
        ShowMessageDialog(title, message, Loc.T("Common_Ok"), cancelText: null);

    public void ShowError(string title, string message) =>
        ShowMessageDialog(title, message, Loc.T("Common_Ok"), cancelText: null, isWarning: true);

    /// <summary>
    /// Mensagem com um botão (OK) ou dois (Sim / Não). Enter confirma, Esc cancela.
    /// Devolve true se o botão principal foi escolhido.
    /// </summary>
    private static bool ShowMessageDialog(string title, string message, string confirmText, string? cancelText, bool isWarning = false)
    {
        var dialog = CreateDarkDialog(title, minWidth: 360);
        dialog.MaxWidth = 560;
        var root = CreateRoot();

        var text = CreateMessage(message);
        if (isWarning)
        {
            var row = new DockPanel();
            var icon = new TextBlock
            {
                Text = "⚠", // ⚠
                FontSize = 20,
                Foreground = new SolidColorBrush(Color.FromRgb(0xF5, 0xA6, 0x23)),
                Margin = new Thickness(0, 0, 12, 0),
                VerticalAlignment = VerticalAlignment.Top
            };
            DockPanel.SetDock(icon, Dock.Left);
            row.Children.Add(icon);
            row.Children.Add(text);
            root.Children.Add(row);
        }
        else
        {
            root.Children.Add(text);
        }

        var buttons = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            HorizontalAlignment = HorizontalAlignment.Right,
            Margin = new Thickness(0, 20, 0, 0)
        };
        if (cancelText is not null)
        {
            var cancelBtn = CreateDialogButton(cancelText, isPrimary: false);
            cancelBtn.IsCancel = true;
            cancelBtn.Margin = new Thickness(0, 0, 8, 0);
            buttons.Children.Add(cancelBtn);
        }
        var okBtn = CreateDialogButton(confirmText, isPrimary: true);
        okBtn.IsDefault = true;
        if (cancelText is null) okBtn.IsCancel = true; // só OK: Esc também fecha
        okBtn.Click += (_, _) => dialog.DialogResult = true;
        buttons.Children.Add(okBtn);
        root.Children.Add(buttons);

        dialog.Content = root;
        dialog.Loaded += (_, _) => okBtn.Focus();
        return dialog.ShowDialog() == true;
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
        var dialog = new Window
        {
            Title = title,
            MinWidth = minWidth,
            SizeToContent = SizeToContent.WidthAndHeight,
            WindowStartupLocation = WindowStartupLocation.CenterOwner,
            Owner = Application.Current.MainWindow,
            ResizeMode = ResizeMode.NoResize,
            ShowInTaskbar = false
        };
        dialog.SetResourceReference(FrameworkElement.StyleProperty, "TankWindowStyle"); // cabeçalho no tema (8E)
        // Cores do tema (8F); os textos do diálogo herdam o Foreground da janela.
        dialog.SetResourceReference(Control.BackgroundProperty, "PanelBackgroundBrush");
        dialog.SetResourceReference(Control.ForegroundProperty, "TextPrimaryBrush");
        return dialog;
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
