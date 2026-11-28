using System.Windows;
using System.Windows.Input;
using PrivateType.Core.Vocabulary;

namespace PrivateType.App.Vocabulary;

// Previews a parsed pack file. Nothing is installed until Import succeeds validation.
public partial class ImportPackWindow : Window
{
    private readonly IReadOnlyList<string> phrases;
    private readonly VocabularyEditor vocabulary;

    public ImportPackWindow(string fileName, IReadOnlyList<string> phrases, VocabularyEditor vocabulary)
    {
        InitializeComponent();
        this.phrases = phrases;
        this.vocabulary = vocabulary;
        FileText.Text = fileName;
        NameBox.Text = vocabulary.SuggestName(VocabularyEditor.NameFromFile(fileName));
        PhraseList.ItemsSource = phrases;
        CountText.Text = $"{phrases.Count} {(phrases.Count == 1 ? "PHRASE" : "PHRASES")}";
        UpdateState();
    }

    public VocabularyPack? Result { get; private set; }

    private void InputChanged(object sender, RoutedEventArgs e)
    {
        if (ImportButton is not null)
            UpdateState();
    }

    private void UpdateState()
    {
        var name = NameBox.Text.Trim();
        ErrorText.Text = name.Length > 0 && vocabulary.IsNameTaken(name) ? "A pack with this name is already installed. Choose another name." : string.Empty;
        ImportButton.IsEnabled = name.Length > 0 && ErrorText.Text.Length == 0;
    }

    private void Import(object sender, RoutedEventArgs e)
    {
        var candidate = new VocabularyPack(NameBox.Text.Trim(), EnabledBox.IsChecked == true, phrases);
        if (vocabulary.ValidateAdding(candidate) is { } error)
        {
            ErrorText.Text = error;
            return;
        }

        Result = candidate;
        DialogResult = true;
    }

    private void DragWindow(object sender, MouseButtonEventArgs e)
    {
        if (e.LeftButton == MouseButtonState.Pressed)
            DragMove();
    }
}
