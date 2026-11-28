using System.Collections.ObjectModel;
using System.ComponentModel;
using System.IO;
using System.Runtime.CompilerServices;
using PrivateType.Core.Vocabulary;

namespace PrivateType.App.Vocabulary;

public sealed class VocabularyPhraseEditor(string phrase) : INotifyPropertyChanged
{
    private string phrase = phrase;

    public event PropertyChangedEventHandler? PropertyChanged;

    public string Phrase
    {
        get => phrase;
        set
        {
            phrase = value;
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Phrase)));
        }
    }
}

public sealed class VocabularyCorrectionEditor(string heard, string phrase) : INotifyPropertyChanged
{
    private string heard = heard;
    private string phrase = phrase;

    public event PropertyChangedEventHandler? PropertyChanged;

    public string Heard
    {
        get => heard;
        set
        {
            heard = value;
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Heard)));
        }
    }

    public string Phrase
    {
        get => phrase;
        set
        {
            phrase = value;
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Phrase)));
        }
    }

    public bool IsBlank => string.IsNullOrWhiteSpace(heard) && string.IsNullOrWhiteSpace(phrase);
}

public sealed class VocabularyPackItem : INotifyPropertyChanged
{
    private VocabularyPack pack;

    public VocabularyPackItem(VocabularyPack pack) => this.pack = pack;

    public event PropertyChangedEventHandler? PropertyChanged;

    public string Name => pack.Name;

    public IReadOnlyList<string> Phrases => pack.Phrases;

    public bool IsEnabled
    {
        get => pack.IsEnabled;
        set
        {
            pack = pack with { IsEnabled = value };
            Notify();
        }
    }

    public string Summary => $"{pack.Phrases.Count} {(pack.Phrases.Count == 1 ? "phrase" : "phrases")}";

    public string ToggleName => $"Use pack {pack.Name}";

    public VocabularyPack ToPack() => pack;

    internal void Replace(VocabularyPack replacement)
    {
        pack = replacement;
        Notify(nameof(Name));
        Notify(nameof(Phrases));
        Notify(nameof(IsEnabled));
        Notify(nameof(Summary));
        Notify(nameof(ToggleName));
    }

    private void Notify([CallerMemberName] string? propertyName = null) => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));
}

// Edits the vocabulary in Settings: phrases, corrections, and packs, all kept until Save or Cancel.
public sealed class VocabularyEditor : INotifyPropertyChanged
{
    public VocabularyEditor(
        IReadOnlyList<VocabularyEntry> entries,
        IReadOnlyList<VocabularyPack>? packs = null,
        IReadOnlyList<VocabularyCorrection>? corrections = null,
        bool correctAfterDictation = true)
    {
        foreach (var entry in entries)
            Rows.Add(Track(new VocabularyPhraseEditor(entry.Phrase)));
        foreach (var pack in (packs ?? []).OrderBy(pack => pack.Name, StringComparer.CurrentCultureIgnoreCase))
            PackItems.Add(Track(new VocabularyPackItem(pack)));
        foreach (var correction in corrections ?? [])
            CorrectionRows.Add(new VocabularyCorrectionEditor(correction.Heard, correction.Phrase));
        CorrectAfterDictation = correctAfterDictation;
    }

    public event PropertyChangedEventHandler? PropertyChanged;

    public bool CorrectAfterDictation { get; set; }

    public ObservableCollection<VocabularyPhraseEditor> Rows { get; } = [];

    public ObservableCollection<VocabularyCorrectionEditor> CorrectionRows { get; } = [];

    public ObservableCollection<VocabularyPackItem> PackItems { get; } = [];

    public bool IsEmpty => Rows.Count == 0;

    public bool HasPhrases => Phrases.Count > 0;

    public bool HasCorrections => CorrectionRows.Count > 0;

    public bool HasNoCorrections => !HasCorrections;

    public bool HasNoPacks => PackItems.Count == 0;

    public string EmptyText => "No vocabulary yet. Add a word or phrase only when the model repeatedly gets it wrong.";

    public string CorrectionsEmptyText => "No corrections yet. Teach from last dictation adds them, or add one here.";

    public string PacksEmptyText => "No packs yet. Packs are files you download or receive, then import here. PrivateType never downloads them.";

    public string StoredText => string.Create(System.Globalization.CultureInfo.InvariantCulture,
        $"{Entries.Count + PackItems.Sum(pack => pack.Phrases.Count):N0} of {VocabularyRules.MaximumStoredPhrases:N0} phrases stored.");

    // Rows left blank are dropped; everything else is normalized and validated as typed.
    public IReadOnlyList<VocabularyEntry> Entries =>
        Rows.Where(row => !string.IsNullOrWhiteSpace(row.Phrase))
            .Select(row => new VocabularyEntry(VocabularyRules.Normalize(row.Phrase)))
            .ToArray();

    // Your own phrases, once each, for export.
    public IReadOnlyList<string> Phrases => Entries.Select(entry => entry.Phrase).Distinct(StringComparer.Ordinal).ToArray();

    public IReadOnlyList<VocabularyPack> Packs => PackItems.Select(pack => pack.ToPack()).ToArray();

    // Rows left completely blank are dropped; half-filled rows are kept so validation can explain them.
    public IReadOnlyList<VocabularyCorrection> Corrections =>
        CorrectionRows.Where(row => !row.IsBlank)
            .Select(row => new VocabularyCorrection(VocabularyRules.Normalize(row.Heard ?? string.Empty), VocabularyRules.Normalize(row.Phrase ?? string.Empty)))
            .ToArray();

    public VocabularyPhraseEditor Add()
    {
        var row = Track(new VocabularyPhraseEditor(string.Empty));
        Rows.Add(row);
        NotifyRows();
        return row;
    }

    public void Remove(VocabularyPhraseEditor row)
    {
        Rows.Remove(row);
        NotifyRows();
    }

    public VocabularyCorrectionEditor AddCorrection()
    {
        var row = new VocabularyCorrectionEditor(string.Empty, string.Empty);
        CorrectionRows.Add(row);
        NotifyCorrections();
        return row;
    }

    public void RemoveCorrection(VocabularyCorrectionEditor row)
    {
        CorrectionRows.Remove(row);
        NotifyCorrections();
    }

    public string? ValidateAdding(VocabularyPack candidate) => VocabularyRules.Validate(Entries, [.. Packs, candidate]);

    public string? ValidateReplacing(VocabularyPackItem item, VocabularyPack candidate) =>
        VocabularyRules.Validate(Entries, PackItems.Select(pack => ReferenceEquals(pack, item) ? candidate : pack.ToPack()).ToArray());

    public bool IsNameTaken(string name, VocabularyPackItem? except = null) =>
        PackItems.Any(pack => !ReferenceEquals(pack, except) && string.Equals(pack.Name, name.Trim(), StringComparison.Ordinal));

    // "Software development", then "Software development (2)", and so on.
    public string SuggestName(string baseName)
    {
        var name = string.IsNullOrWhiteSpace(baseName) ? "Vocabulary pack" : baseName.Trim();
        if (!IsNameTaken(name))
            return name;
        for (var index = 2; ; index++)
        {
            var candidate = $"{name} ({index})";
            if (!IsNameTaken(candidate))
                return candidate;
        }
    }

    // "software-development.privatetype-vocabulary.json" -> "Software development".
    public static string NameFromFile(string path)
    {
        var name = Path.GetFileName(path);
        name = name.EndsWith(VocabularyPackCodec.Extension, StringComparison.OrdinalIgnoreCase)
            ? name[..^VocabularyPackCodec.Extension.Length]
            : Path.GetFileNameWithoutExtension(name);
        name = name.Replace('-', ' ').Replace('_', ' ').Trim();
        return name.Length == 0 ? name : char.ToUpperInvariant(name[0]) + name[1..];
    }

    // Packs are listed by name, so a new one takes its place in that order.
    public void AddPack(VocabularyPack pack)
    {
        var item = Track(new VocabularyPackItem(pack));
        var index = PackItems.TakeWhile(existing => StringComparer.CurrentCultureIgnoreCase.Compare(existing.Name, pack.Name) <= 0).Count();
        PackItems.Insert(index, item);
        NotifyPacks();
    }

    public void ReplacePack(VocabularyPackItem item, VocabularyPack replacement)
    {
        item.Replace(replacement);
        NotifyPacks();
    }

    public void RemovePack(VocabularyPackItem item)
    {
        PackItems.Remove(item);
        NotifyPacks();
    }

    private VocabularyPhraseEditor Track(VocabularyPhraseEditor row)
    {
        row.PropertyChanged += (_, _) => NotifyPhrases();
        return row;
    }

    private VocabularyPackItem Track(VocabularyPackItem item)
    {
        item.PropertyChanged += (_, _) => Notify(nameof(StoredText));
        return item;
    }

    private void NotifyRows()
    {
        Notify(nameof(IsEmpty));
        NotifyPhrases();
    }

    private void NotifyPhrases()
    {
        Notify(nameof(StoredText));
        Notify(nameof(HasPhrases));
    }

    private void NotifyCorrections()
    {
        Notify(nameof(HasCorrections));
        Notify(nameof(HasNoCorrections));
    }

    private void NotifyPacks()
    {
        Notify(nameof(HasNoPacks));
        Notify(nameof(StoredText));
    }

    private void Notify([CallerMemberName] string? propertyName = null) => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));
}
