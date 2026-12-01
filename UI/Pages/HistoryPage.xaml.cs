using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using VoxType.Services;

namespace VoxType.UI.Pages;

/// <summary>
/// Master–Detail History: real-time search, language/engine/date filters,
/// a master list with a selectable detail pane (copy/delete), clear-all with
/// a confirmed dark dialog, and a friendly empty state.
/// </summary>
public partial class HistoryPage : UserControl
{
    private List<HistoryEntry> _all = new();
    private HistoryEntry? _selected;

    public HistoryPage()
    {
        InitializeComponent();
        Loaded += OnLoaded;
        Unloaded += OnUnloaded;
    }

    private void OnLoaded(object sender, RoutedEventArgs e)
    {
        Refresh();
        ToggleEmptyState();
    }

    private void OnUnloaded(object sender, RoutedEventArgs e)
    {
        HistoryList.SelectionChanged -= HistoryList_SelectionChanged;
    }

    private void Refresh()
    {
        HistoryList.SelectionChanged -= HistoryList_SelectionChanged;
        if (Application.Current is App app)
        {
            _all = app.HistoryService.GetRecentEntries(1000).ToList();
        }
        else
        {
            _all = new List<HistoryEntry>();
        }
        RefreshSummary();
        ApplyFilters();
        ToggleEmptyState();
        HistoryList.SelectionChanged += HistoryList_SelectionChanged;
    }

    private void RefreshSummary()
    {
        if (Application.Current is App app)
        {
            TotalText.Text = app.HistoryService.GetTotalCount().ToString("N0");
            BnText.Text = app.HistoryService.GetCountByLanguage("BN").ToString("N0");
            EnText.Text = app.HistoryService.GetCountByLanguage("EN").ToString("N0");
            WordsText.Text = app.HistoryService.GetTotalWordCount().ToString("N0");
        }
    }

    private void ApplyFilters()
    {
        IEnumerable<HistoryEntry> items = _all;

        string search = SearchBox.Text?.Trim() ?? string.Empty;
        if (search.Length > 0)
        {
            items = items.Where(x => x.Text.Contains(search, StringComparison.OrdinalIgnoreCase));
        }

        items = LangFilter.SelectedIndex switch
        {
            1 => items.Where(x => string.Equals(x.Language, "BN", StringComparison.OrdinalIgnoreCase)),
            2 => items.Where(x => string.Equals(x.Language, "EN", StringComparison.OrdinalIgnoreCase)),
            _ => items
        };

        items = EngineFilter.SelectedIndex switch
        {
            1 => items.Where(x => string.Equals(x.Engine, "Whisper", StringComparison.OrdinalIgnoreCase)),
            2 => items.Where(x => string.Equals(x.Engine, "Gemini", StringComparison.OrdinalIgnoreCase)),
            _ => items
        };

        DateTime now = DateTime.Now;
        items = DateFilter.SelectedIndex switch
        {
            1 => items.Where(x => x.CreatedAt.Date == now.Date),
            2 => items.Where(x => x.CreatedAt.Date == now.Date.AddDays(-1)),
            3 => items.Where(x => x.CreatedAt.Date >= now.Date.AddDays(-7)),
            _ => items
        };

        List<HistoryEntry> list = items.ToList();
        HistoryList.ItemsSource = list;
        MasterEmpty.Visibility = list.Count == 0 && _all.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
    }

    private void ToggleEmptyState()
    {
        EmptyState.Visibility = _all.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
    }

    private void SearchBox_TextChanged(object sender, TextChangedEventArgs e)
    {
        if (!IsLoaded) return;
        ApplyFilters();
    }

    private void Filter_Changed(object sender, SelectionChangedEventArgs e)
    {
        if (!IsLoaded) return;
        ApplyFilters();
    }

    private void ClearFilters_Click(object sender, RoutedEventArgs e)
    {
        SearchBox.Text = string.Empty;
        LangFilter.SelectedIndex = 0;
        EngineFilter.SelectedIndex = 0;
        DateFilter.SelectedIndex = 0;
        ApplyFilters();
    }

    private void HistoryList_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        _selected = HistoryList.SelectedItem as HistoryEntry;
        DetailContent.Visibility = _selected is not null ? Visibility.Visible : Visibility.Collapsed;
        DetailEmpty.Visibility = _selected is null ? Visibility.Visible : Visibility.Collapsed;

        if (_selected is { } entry)
        {
            DetailText.Text = entry.Text;
            int words = entry.Text.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries).Length;
            DetailMeta.Text = $"Language: {entry.Language}    Engine: {entry.Engine}    Words: {words:N0}    {entry.CreatedAt:g}";
        }
    }

    private void CopyDetail_Click(object sender, RoutedEventArgs e)
    {
        if (_selected is null) return;
        Clipboard.SetText(DetailText.SelectedText.Length > 0 ? DetailText.SelectedText : DetailText.Text);

        CopyDetailBtn.Content = "Copied!";
        var timer = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromMilliseconds(900) };
        timer.Tick += (_, _) => { CopyDetailBtn.Content = "Copy"; timer.Stop(); };
        timer.Start();
    }

    private void DeleteDetail_Click(object sender, RoutedEventArgs e)
    {
        if (_selected is null) return;
        bool ok = ConfirmationDialog.Confirm(
            Window.GetWindow(this), "Delete Entry",
            "Delete this transcription record permanently?", "Delete", "Cancel");
        if (!ok) return;

        (Application.Current as App)?.HistoryService.DeleteEntry(_selected.Id);
        Refresh();
    }

    private void ClearAll_Click(object sender, RoutedEventArgs e)
    {
        bool ok = ConfirmationDialog.Confirm(
            Window.GetWindow(this), "Clear History",
            "This permanently deletes every saved transcription on this device. Continue?",
            "Delete All", "Cancel");
        if (!ok) return;

        (Application.Current as App)?.HistoryService.ClearAll();
        Refresh();
    }

    private void RestoreSample_Click(object sender, RoutedEventArgs e)
    {
        if (Application.Current is not App app) return;
        app.HistoryService.AddEntry("এই মুহূর্তে আপনার চেকড ইন কমিটিং হচ্ছে", "BN", "Gemini");
        app.HistoryService.AddEntry("আমরা ভয়েজ টাইপিং টেস্ট করছি", "BN", "Whisper");
        app.HistoryService.AddEntry("deploy the microsoft azure function tonight", "EN", "Whisper");
        app.HistoryService.AddEntry("install whisper net and run the model", "EN", "Gemini");
        Refresh();
    }
}