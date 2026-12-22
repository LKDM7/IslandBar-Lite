using System.IO;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Input;

namespace IslandBar;

// Onglet Notes : texte libre enregistré dans notes.txt, avec des cases à cocher (voir Memo).
public partial class MainWindow
{
    void LoadMemo()
    {
        memoLoaded = true;
        try
        {
            MemoBox.Text = Memo.Load(Memo.FilePath);
            MemoBox.TextChanged += (_, _) => ScheduleMemoSave(1); // branché après la lecture : le texte chargé n'est pas une frappe
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Log(ex);
            MemoBox.IsReadOnly = true; // écrire par-dessus effacerait les notes qu'on n'a pas pu lire
            MemoBox.Text = Strings.MemoUnreadable;
        }
    }

    void ScheduleMemoSave(int seconds)
    {
        memoSave.Stop();
        memoSave.Interval = TimeSpan.FromSeconds(seconds);
        memoSave.Start();
    }

    void SaveMemo()
    {
        memoSave.Stop();
        try
        {
            Memo.Save(Memo.FilePath, MemoBox.Text);
            MemoWarning.Visibility = Visibility.Collapsed;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Log(ex);
            MemoWarning.Visibility = Visibility.Visible;
            if (!shuttingDown) ScheduleMemoSave(5);
        }
    }

    async void CopyMemo(object sender, RoutedEventArgs e)
    {
        if (MemoBox.Text.Length == 0) return;
        try { Clipboard.SetText(MemoBox.Text); }
        catch (ExternalException ex) // presse-papiers tenu par une autre appli
        {
            Log(ex);
            return;
        }
        CopyButton.Content = Strings.Copied;
        await Task.Delay(1500);
        CopyButton.Content = Strings.CopyAll;
    }
    // Par la sélection plutôt qu'en remplaçant tout le texte : Ctrl+Z et la position dans la page restent.
    void EditMemo((int At, int Remove, string Insert) edit, int caret)
    {
        MemoBox.Select(edit.At, edit.Remove);
        MemoBox.SelectedText = edit.Insert;
        MemoBox.CaretIndex = caret;
    }

    void MemoKey(object sender, KeyEventArgs e)
    {
        if (e.Key != Key.Enter || Keyboard.Modifiers != ModifierKeys.None || MemoBox.IsReadOnly || MemoBox.SelectionLength > 0) return;
        if (Memo.ListEnter(MemoBox.Text, MemoBox.CaretIndex) is not { } edit) return;
        e.Handled = true;
        EditMemo(edit, edit.At + edit.Insert.Length);
    }

    void MemoClick(object sender, MouseButtonEventArgs e)
    {
        if (MemoBox.IsReadOnly || MemoBox.SelectionLength > 0) return; // une sélection à la souris finie sur une case ne la coche pas
        var at = MemoBox.GetCharacterIndexFromPoint(e.GetPosition(MemoBox), snapToText: false);
        if (Memo.Tick(MemoBox.Text, at) is { } edit) EditMemo(edit, MemoBox.CaretIndex);
    }

    void ListClick(object sender, RoutedEventArgs e)
    {
        if (MemoBox.IsReadOnly) return;
        var caret = MemoBox.CaretIndex;
        var edit = Memo.ListToggle(MemoBox.Text, caret);
        EditMemo(edit, Math.Max(edit.At, caret + edit.Insert.Length - edit.Remove));
        MemoBox.Focus();
    }
}
