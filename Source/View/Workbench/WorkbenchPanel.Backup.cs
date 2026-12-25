using System;
using System.Collections.Generic;
using System.Globalization;
using BitSorter.Board;
using UnityEngine.SceneManagement;

namespace BitSorter.View
{
    /// <summary>
    /// FILE, BACK UP ALL MY WORK and BRING BACK A BACKUP: every circuit, every exercise's answer and what is solved, in one
    /// file, to be kept somewhere else or taken to another computer (<see cref="ProgressStore.Backup"/>). Bringing one back asks
    /// whether to add it to what is here, which loses nothing, or to put it in place of what is here.
    /// </summary>
    public sealed partial class WorkbenchPanel
    {
        /// <summary>The answers to a backup picked.</summary>
        public const string AddBackup = "ADD IT TO WHAT IS HERE", ReplaceWithBackup = "REPLACE WHAT IS HERE";

        /// <summary>What is refused while the save is held, when nothing brought back would be kept.</summary>
        public const string NothingBroughtBackWhileHeld = "nothing can be brought back while the save is held: FILE, RELOAD THE SAVE first";

        /// <summary>Whether the file the page is reading is a backup to bring back.</summary>
        private bool _bringingBack;

        /// <summary>Saves everything as one file; its name, or null when it was not saved.</summary>
        public string BackUp()
        {
            LeaveTheTypedCode();   // the code on screen is work too
            KeepMyCircuit(now: true);
            string text = Store()?.Backup();
            if (text == null)
            {
                Notice("there is nothing read to back up: FILE, RELOAD THE SAVE reads the save again");
                return null;
            }
            return SaveExport("BitSorter backup " + DateTime.Now.ToString("yyyy-MM-dd HHmm", CultureInfo.InvariantCulture) + ".json",
                new System.Text.UTF8Encoding(false).GetBytes(text), "application/json");
        }

        /// <summary>FILE, BRING BACK A BACKUP: the file asked for in the page's own picker, read by <see cref="BringBack"/>.</summary>
        private void PickBackup()
        {
            if (Held() != SaveHold.None)
            {
                Notice(NothingBroughtBackWhileHeld);
                return;
            }
            _comparing = false;
            _bringingBack = true;
            FileImport.PickBackup();
        }

        /// <summary>The backup <paramref name="files"/> is, and the question what to do with it; or why it is none.</summary>
        public void BringBack(IReadOnlyList<SourceFile> files)
        {
            if (files == null || files.Count == 0)
                return;
            if (files.Count > 1 || files[0].Text == null)
            {
                Notice(files.Count > 1 ? "pick one backup, not " + files.Count.ToString(CultureInfo.InvariantCulture) + " files"
                    : files[0].Size > ProgressStore.MostBackup ? "that file is too large to be a backup" : "that file could not be read: pick it again");
                return;
            }
            ProgressFile backup = ProgressStore.ReadBackup(files[0].Text, out string why);
            if (backup == null)
            {
                Notice(why);
                return;
            }

            (int circuits, int solved) = ProgressStore.InBackup(backup);
            _ask.Ask(UnderTheFileChip(), "This backup holds " + Count(circuits, "circuit") + " and " + Count(solved, "solved exercise") + ".\n" +
                "Adding it keeps everything you have here. Replacing removes what you have here first, and cannot be undone.",
                AddBackup, () => AddTheBackup(backup), ReplaceWithBackup, () => ReplaceWithTheBackup(backup));
        }

        private void AddTheBackup(ProgressFile backup)
        {
            ProgressStore store = StoreToChange();
            if (store == null)
                return;
            LeaveTheTypedCode();
            KeepMyCircuit(now: true);
            BackupAdded added = store.Add(backup, _documentKey);
            if (StartPageShowing)
                ShowHome();   // its recent circuits and the next exercise, read again
            Notice(store.LastError != null ? CouldNotSave + store.LastError : AddedWords(added));
        }

        /// <summary>What a backup brought, in words: what was added, and whatever was not, and why.</summary>
        public static string AddedWords(BackupAdded added)
        {
            string says = "added " + Count(added.Circuits, "circuit") + " and " + Count(added.Solved, "solved exercise");
            if (added.Renamed > 0)
                says += ", " + added.Renamed.ToString(CultureInfo.InvariantCulture) + " under a new name";
            if (added.Same > 0)
                says += "; " + Count(added.Same, "circuit") + (added.Same == 1 ? " was" : " were") + " here already";
            if (added.AnswersLeft > 0)
                says += "; " + Count(added.AnswersLeft, "exercise") + (added.AnswersLeft == 1 ? " keeps the answer" : " keep the answers") + " you have here";
            if (added.ProgramLeft)
                says += "; the processors keep the machine code you have here";
            return says;
        }

        private void ReplaceWithTheBackup(ProgressFile backup)
        {
            ProgressStore store = StoreToChange();
            if (store == null)
                return;
            MarkKept();   // what is open goes with the rest, and is not written into the save that takes its place
            store.ReplaceWith(backup);
            if (store.LastError != null)
            {
                Notice(CouldNotSave + store.LastError);
                return;
            }
            SceneManager.LoadScene(SceneManager.GetActiveScene().name, LoadSceneMode.Single);   // opened afresh, on what it now holds
        }

        /// <summary>The save, where it can be written; else null, said: another window may have saved while the question was up.</summary>
        private ProgressStore StoreToChange()
        {
            ProgressStore store = Store();
            if (store != null && store.Held == SaveHold.None)
                return store;
            Notice(NothingBroughtBackWhileHeld);
            return null;
        }
    }
}
