using System.Collections.Generic;
using BitSorter.Board;
using BitSorter.ViewModel;

namespace BitSorter.View
{
    /// <summary>
    /// The student's circuits (Part 15a): the workbench shows one at a time, each kept in the save under its key
    /// (<see cref="Documents"/>). MY CIRCUIT is the first and always there; FILE makes a NEW one, OPENs another, and RENAMEs
    /// or DELETEs the one open (asking first), and an import opens as a circuit of its own. The SAMPLE chip's first place
    /// is the circuit open, as it was MY CIRCUIT's.
    /// </summary>
    public sealed partial class WorkbenchPanel
    {
        private string _documentKey = WorkbenchSamples.MyCircuitKey;
        private WaveRenameField _circuitName;
        private bool _renamingCircuit;
        private DocumentMenu _openMenu;

        /// <summary>The key of the circuit open, or that the SAMPLE chip goes back to from a sample.</summary>
        public string DocumentKey => _documentKey;

        /// <summary>The field NEW and RENAME ask a circuit's name in.</summary>
        public WaveRenameField CircuitNameField => _circuitName;

        /// <summary>FILE, OPEN's list.</summary>
        public DocumentMenu OpenMenu => _openMenu;

        private void BuildDocuments(SchematicPalette palette)
        {
            _circuitName = WaveRenameField.Build(_shell, transform, palette, CircuitNamed, WaveRenameField.CircuitNameName,
                "NAME THE NEW CIRCUIT", "letters, digits and spaces");
            _openMenu = DocumentMenu.Build(_shell, transform, palette, OpenDocument);
            _sampleMenu = SampleMenu.Build(_shell, transform, palette, ShowSample, OpenOpenMenu);
        }

        /// <summary>Every document's key the save holds, MY CIRCUIT's whether it has been kept yet or not.</summary>
        private string[] DocumentKeys()
        {
            var keys = new List<string> { WorkbenchSamples.MyCircuitKey };
            ProgressStore store = Store();
            if (store != null)
                foreach (string key in store.ProjectKeys())
                    if (!keys.Contains(key))
                        keys.Add(key);
            return keys.ToArray();
        }

        /// <summary>The circuit under <paramref name="key"/> as the save keeps it, or a blank one named for it the first time.</summary>
        private static Project Document(string key)
        {
            ProgressStore store = Store();
            if (store != null && store.TryGetProject(key, out Project kept, new List<string>()) && kept.TopModule != null)
                return kept;
            return key == WorkbenchSamples.MyCircuitKey ? WorkbenchSamples.Blank() : Project.New(Documents.ModuleNameFor(Documents.NameOf(key)));
        }

        /// <summary>The room the SAMPLE chip has for its words: the longest sample's, which its width was made for.</summary>
        private float _chipTextWidth = float.MaxValue;

        /// <summary>
        /// What the SAMPLE chip says for the circuit open: its name, shortened with "..." to the chip's room. A name can be
        /// longer than any sample's, and the chip clipping its own text would clip the S key beside it too.
        /// </summary>
        private string DocumentCaption()
        {
            if (_exercise != null)
                return UiTheme.Shortened(ExerciseHeading(_exercise), _chipTextWidth, UiType.Body);
            if (_documentKey == WorkbenchSamples.MyCircuitKey)
                return SampleCaption(0);

            return UiTheme.Shortened(Documents.NameOf(_documentKey).ToUpperInvariant(), _chipTextWidth, UiType.Body);
        }

        /// <summary>
        /// What an export of what is shown is named after: a circuit of the student's by its name, MY CIRCUIT and a sample by
        /// theirs. Every circuit was exported as MY CIRCUIT, so on a desktop the second's zip overwrote the first's (the #83
        /// review).
        /// </summary>
        private string ExportName() =>
            _sample == 0 && _exercise != null ? _exercise.Id
            : _sample == 0 && Documents.IsOwn(_documentKey) ? Documents.NameOf(_documentKey) : WorkbenchSamples.Chip[_sample].Name;

        /// <summary>What the SAMPLE chip says for its place <paramref name="sample"/>: the circuit open, or a sample.</summary>
        private string ChipCaption(int sample) => sample == 0 ? DocumentCaption() : SampleCaption(sample);

        /// <summary>
        /// Opens the circuit under <paramref name="key"/>: the one open kept first, under its own key, and the new one put at
        /// the front of the save's recent list.
        /// </summary>
        public void OpenDocument(string key)
        {
            if (Root == null || !Documents.IsDocument(key))
                return;
            if (key == _documentKey && _sample == 0 && _exercise == null)
            {
                LeaveHome();   // open already, under the start page or not: building it again would lose its selection and undo
                return;
            }
            LeaveTheTypedCode();   // the code on screen kept with the circuit (Part 16d's sweep)

            KeepMyCircuit(now: true);
            MarkKept();   // kept: nothing of it, nor what is typed into it, is written under the next key
            LeaveTheExercise();
            _documentKey = key;

            ProgressStore store = Store();
            if (store != null)
            {
                store.Touch(key);
                // Said to be open before it is, so that this one write is all that opening takes: writing it down once open
                // wrote the whole save again, 0.6 s of a big circuit. Marked as a launch marks what it opens, so a circuit that
                // stops the page sends the next launch to the start page, not into it again.
                store.LastOpen = key;
                MarkTheOpening(key);
                store.Save();
            }

            ShowSample(0, underThePage: false);   // asked already, before the key changed: never asked under the new one

            // Not written, tried twice: kept as an edit is, said and tried again until it is. A circuit just imported is in no
            // save yet, and nothing said so until it was edited.
            if (store?.LastError != null && _sample == 0 && _exercise == null && _documentKey == key)
                _keptProject = null;
        }

        /// <summary>FILE, OPEN: the circuits, the most recent first, under the FILE chip.</summary>
        public void OpenOpenMenu()
        {
            ProgressStore store = Store();
            _openMenu?.Open(UnderTheFileChip(), Documents.InOrder(DocumentKeys(), store != null ? store.Recent : null), _sample == 0 ? _documentKey : null);
        }

        /// <summary>
        /// The header's name of what is open: a list to choose from, the circuit open, the samples and OPEN. A click on it stepped
        /// to the next sample, so a student who clicked their own circuit's name found another circuit in its place.
        /// </summary>
        public void OpenSampleMenu() => _sampleMenu?.Open(UnderTheChip(SampleButton), DocumentCaption(), _sample);

        /// <summary>The list under the header's name of what is open.</summary>
        public SampleMenu SampleMenu => _sampleMenu;

        private SampleMenu _sampleMenu;

        /// <summary>FILE, NEW: a name asked for, a free one offered.</summary>
        public void AskNewCircuit() => AskNewCircuit(UnderTheFileChip());

        /// <summary>The start page's NEW CIRCUIT: the name asked for under the button pressed, not across the window under FILE.</summary>
        private void AskNewCircuitHere() => AskNewCircuit(StartPageShowing ? UnderTheChip(StartNewItem) : UnderTheFileChip());

        private void AskNewCircuit(UnityEngine.Vector2 at)
        {
            _renamingCircuit = false;
            _circuitName?.Open(Documents.FreeName(DocumentKeys()), at, "NAME THE NEW CIRCUIT", "CREATE");
        }

        /// <summary>FILE, RENAME: the circuit open's name asked for again; MY CIRCUIT's may not be.</summary>
        public void AskRenameCircuit()
        {
            if (_sample != 0 || !Documents.IsOwn(_documentKey))
            {
                Notice((_sample != 0 ? "a sample" : _exercise != null ? "an exercise" : "MY CIRCUIT") + " keeps its name: FILE, NEW makes a circuit you can name");
                return;
            }

            _renamingCircuit = true;
            _circuitName?.Open(Documents.NameOf(_documentKey), UnderTheFileChip(), "RENAME THIS CIRCUIT", "RENAME");
        }

        private void CircuitNamed(string name)
        {
            string why = Documents.WhyNotName(name, DocumentKeys(), _renamingCircuit ? _documentKey : null);
            if (why != null)
            {
                Notice(why);
                return;
            }

            if (_renamingCircuit)
                RenameCircuit(name);
            else
                NewCircuit(name);
        }

        /// <summary>A new, blank circuit called <paramref name="name"/>, opened; refused, saying why, for a name it may not have.</summary>
        public void NewCircuit(string name)
        {
            string why = Documents.WhyNotName(name, DocumentKeys());
            if (why != null)
            {
                Notice(why);
                return;
            }
            LeaveTheTypedCode();   // the code on screen kept with the circuit before the new one is made (Part 16d's sweep)

            name = name.Trim();
            string key = Documents.KeyOf(name);
            ProgressStore store = Store();
            if (store != null)
                store.SetProject(key, Project.New(Documents.ModuleNameFor(name)));
            OpenDocument(key);
            Notice("made the circuit " + name + ": FILE, OPEN goes back to any other");
        }

        /// <summary>The circuit open renamed <paramref name="name"/>; refused, saying why, for MY CIRCUIT or a name it may not have.</summary>
        public void RenameCircuit(string name)
        {
            string why = !Documents.IsOwn(_documentKey) ? "MY CIRCUIT keeps its name." : Documents.WhyNotName(name, DocumentKeys(), _documentKey);
            if (why != null)
            {
                Notice(why);
                return;
            }

            KeepMyCircuit(now: true);
            name = name.Trim();
            string key = Documents.KeyOf(name);
            ProgressStore store = Store();
            if (store == null || !store.RenameProject(_documentKey, key))
            {
                Notice("it could not be renamed: the save holds no circuit by its old name");
                return;
            }

            store.Save();
            _documentKey = key;
            SetText(_sampleButton, DocumentCaption());
            Notice("renamed it " + name);
        }

        /// <summary>FILE, DELETE: asks before the circuit open goes; MY CIRCUIT may not.</summary>
        public void AskDeleteCircuit()
        {
            if (_sample != 0 || !Documents.IsOwn(_documentKey))
            {
                Notice(_sample != 0 ? "a sample is not yours to delete: FILE, OPEN goes back to your circuits"
                    : _exercise != null ? "an exercise is always there, so it cannot be deleted: FILE, OPEN goes back to your circuits"
                    : "MY CIRCUIT is always there, so it cannot be deleted");
                return;
            }

            string name = Documents.NameOf(_documentKey);
            _ask.Ask(UnderTheFileChip(), "Delete the circuit " + name + "? It cannot be brought back.", "DELETE " + name.ToUpperInvariant(), DeleteCircuit);
        }

        /// <summary>Whether the circuit open came in by an import, and so can go back to how it came in (Part 15h-4d).</summary>
        private bool CameIn() => _sample == 0 && _exercise == null && Store() is ProgressStore store && store.HasImported(_documentKey);

        /// <summary>FILE, BACK TO AS IMPORTED (Part 15h-4d, asked 2026-10-29): asked first, under the FILE chip.</summary>
        public void AskBackToImported()
        {
            if (!CameIn())
            {
                Notice("only a circuit that was imported goes back to how it came in");
                return;
            }
            // A course template is imported to be written into and stays unlocked; anything else is locked again.
            bool template = Store() is ProgressStore store && store.TryGetImported(_documentKey, out BitSorter.Board.Project kept, null)
                && FromATemplate(kept) > 0;
            _askedBack = _documentKey;
            _ask.Ask(UnderTheFileChip(), template
                    ? "Put this circuit back as it was imported? Everything written into it since goes; Ctrl+Z brings it back."
                    : "Put this circuit back as it was imported? What was changed since goes, and it is locked again; press the lock, then Ctrl+Z, to bring the changes back.",
                "PUT IT BACK", BackToImported);
        }

        // The circuit BACK TO AS IMPORTED was asked of: the answer puts that one back or nothing, whatever is open by then.
        private string _askedBack;

        /// <summary>The circuit open put back as it came in -- one step -- and locked again as an import is, but for a course template.</summary>
        public void BackToImported()
        {
            if (_session == null || _documentKey != _askedBack || !CameIn() || !(Store() is ProgressStore store)
                || !store.TryGetImported(_documentKey, out BitSorter.Board.Project imported, null))
                return;
            bool locked = FromATemplate(imported) == 0;
            BitSorter.Board.EditResult put = _session.PutBack(imported, locked);
            if (!put.Done)
            {
                Notice(put.Refusal);
                return;
            }
            store.SetLocked(_documentKey, locked);
            store.Save();
            Notice("put back as it was imported" + (locked ? ", and locked" : ""));
        }

        /// <summary>The circuit open taken out of the save, and MY CIRCUIT opened in its place.</summary>
        public void DeleteCircuit()
        {
            if (!Documents.IsOwn(_documentKey))
                return;

            string name = Documents.NameOf(_documentKey);
            ProgressStore store = Store();
            if (store != null)
            {
                store.RemoveProject(_documentKey);
                store.Save();
            }

            MarkKept();   // gone with its key: nothing of it, nor what is typed into it, is written under MY CIRCUIT's
            OpenDocument(WorkbenchSamples.MyCircuitKey);
            Notice("deleted the circuit " + name);
        }
    }
}
