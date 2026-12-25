using System;
using System.Collections.Generic;
using BitSorter.Board;
using BitSorter.ViewModel;
using UnityEngine;

namespace BitSorter.View
{
    /// <summary>What bringing back a backup did, for the student to be told.</summary>
    public sealed class BackupAdded
    {
        /// <summary>Circuits added, and how many of those took another name because theirs was a different circuit's here.</summary>
        public int Circuits, Renamed;

        /// <summary>Circuits left out: here already, the same.</summary>
        public int Same;

        /// <summary>Exercises solved in the backup and not here, and answers left out because there is one here.</summary>
        public int Solved, AnswersLeft;

        /// <summary>Whether the backup's machine code was left out, because there is some of the student's own here.</summary>
        public bool ProgramLeft;
    }

    /// <summary>
    /// All of a student's work in one file, and back. The save lives in one browser on one computer, and is gone with the
    /// site's data; a circuit exported is that one circuit. A backup is the save itself, as it is written, under a name of the
    /// day, so it holds whatever a save does and a save copied by hand is one too.
    /// </summary>
    public sealed partial class ProgressStore
    {
        /// <summary>The largest backup read: 64 MB, some way past what a browser keeps for a page.</summary>
        public const long MostBackup = 64L << 20;

        /// <summary>Everything the save holds, as text; null while it could not be read, when this knows nothing of it.</summary>
        public string Backup() => Held == SaveHold.CouldNotRead ? null : JsonUtility.ToJson(ToFile(Guid.NewGuid().ToString("N")), true);

        /// <summary>
        /// The backup <paramref name="text"/> is, read; null, with <paramref name="why"/>, for a file that is no backup or a newer
        /// BitSorter's, which this one would lose part of. Nothing here is changed.
        /// </summary>
        public static ProgressFile ReadBackup(string text, out string why)
        {
            why = null;
            ProgressFile file = null;
            try
            {
                if (!string.IsNullOrWhiteSpace(text) && text.TrimStart()[0] == '{')
                    file = JsonUtility.FromJson<ProgressFile>(text);
            }
            catch (Exception)
            {
                file = null;   // cut short, or no JSON: said below
            }

            // Every save says its format, and nothing else does by that name with circuits or solves beside it.
            if (file == null || file.format <= 0 || (file.projects == null && file.completed == null))
            {
                why = "that is not a BitSorter backup: pick the .json file BACK UP ALL MY WORK made";
                return null;
            }
            if (SaveFile.Newer(file.format, ProjectRecord.Format, text, JsonUtility.ToJson(file)) != null)
            {
                why = "that backup is from a newer BitSorter: open it there, or this one would lose part of it";
                return null;
            }
            return file;
        }

        /// <summary>How many circuits of the student's <paramref name="file"/> holds, and how many solved exercises.</summary>
        public static (int Circuits, int Solved) InBackup(ProgressFile file)
        {
            int circuits = 0;
            foreach (SavedProject saved in file.projects ?? Array.Empty<SavedProject>())
                if (IsWhole(saved) && Documents.IsDocument(saved.key) && !IsBlank(saved.project))
                    circuits++;
            return (circuits, (file.completed ?? Array.Empty<string>()).Length);
        }

        /// <summary>
        /// <paramref name="file"/> added to what is here, and saved: nothing here is changed or lost. A circuit whose name is
        /// another's here is added under a free one, and one that is here already, the same, is left out, so the same backup
        /// brought back twice adds nothing. An exercise keeps the answer it has here. <paramref name="open"/> is the key of what
        /// is on screen, whose next edit would write over what was put under it.
        /// </summary>
        public BackupAdded Add(ProgressFile file, string open)
        {
            var added = new BackupAdded();
            var here = new HashSet<string>(StringComparer.Ordinal);
            foreach (SavedProject saved in _projects)
                here.Add(JsonUtility.ToJson(saved.project));

            foreach (SavedProject saved in file.projects ?? Array.Empty<SavedProject>())
            {
                if (!IsWhole(saved))
                    continue;
                int index = IndexOfProject(saved.key);
                bool free = saved.key != open && (index < 0 || IsBlank(_projects[index].project));
                if (!Documents.IsDocument(saved.key))
                {
                    if (free)
                        Bring(file, saved, saved.key);
                    else if (index < 0 || JsonUtility.ToJson(_projects[index].project) != JsonUtility.ToJson(saved.project))
                        added.AnswersLeft++;
                    continue;
                }

                if (IsBlank(saved.project) && saved.key == WorkbenchSamples.MyCircuitKey)
                    continue;
                if (!here.Add(JsonUtility.ToJson(saved.project)))
                {
                    added.Same++;
                    continue;
                }

                // A name is one circuit's whatever its case, as a new circuit's is.
                string key = saved.key;
                bool named = key == WorkbenchSamples.MyCircuitKey || Documents.WhyNotName(Documents.NameOf(key), null) == null;   // a file edited by hand
                if (!named || !free || (saved.key != WorkbenchSamples.MyCircuitKey && index < 0 && NameTaken(saved.key)))
                {
                    key = Documents.KeyOf(Documents.FreeName(ProjectKeysAnd(WorkbenchSamples.MyCircuitKey), Documents.NameOf(saved.key)));
                    added.Renamed++;
                }
                Bring(file, saved, key);
                added.Circuits++;
            }

            foreach (string id in file.completed ?? Array.Empty<string>())
                if (!string.IsNullOrEmpty(id) && _completed.Add(id))
                    added.Solved++;
            foreach (string id in file.hintsSeen ?? Array.Empty<string>())
                if (!string.IsNullOrEmpty(id))
                    _hintsSeen.Add(id);
            foreach (string id in file.milestones ?? Array.Empty<string>())
                if (!string.IsNullOrEmpty(id))
                    _milestones.Add(id);
            foreach (ExerciseBestRecord best in file.exerciseBests ?? Array.Empty<ExerciseBestRecord>())
                if (best != null)
                    RecordExerciseBest(best.id, best.gates, best.settle >= 0 ? best.settle : (long?)null);
            foreach (SampleProgramRecord chosen in file.samplePrograms ?? Array.Empty<SampleProgramRecord>())
                if (chosen != null && !SamplePrograms(chosen.sample).ContainsKey(chosen.parameter ?? ""))
                    SetSampleProgram(chosen.sample, chosen.parameter, chosen.member);
            if (!string.IsNullOrEmpty(file.ownProgram) && file.ownProgram != OwnProgram)
            {
                if (OwnProgram.Length == 0)
                    OwnProgram = file.ownProgram;
                else
                    added.ProgramLeft = true;
            }
            Save();
            return added;
        }

        /// <summary>Everything here gone, and <paramref name="file"/> in its place, saved.</summary>
        public void ReplaceWith(ProgressFile file)
        {
            Forget();
            Take(file);
            Save();
        }

        /// <summary><paramref name="saved"/> put under <paramref name="key"/>, with what the backup keeps beside it: its lock, how it came in, and code typed and not applied.</summary>
        private void Bring(ProgressFile file, SavedProject saved, string key)
        {
            RemoveProject(key);
            Put(key, saved.project);
            if (Documents.IsDocument(key))
                _recent.Add(key);   // after what was opened here
            if (Array.IndexOf(file.locked ?? Array.Empty<string>(), saved.key) >= 0)
                SetLocked(key, true);
            foreach (SavedProject imported in file.imported ?? Array.Empty<SavedProject>())
                if (IsWhole(imported) && imported.key == saved.key && !HasImported(key))
                    _imported.Add(new SavedProject { key = key, project = imported.project });
            foreach (DraftRecord draft in file.drafts ?? Array.Empty<DraftRecord>())
                if (draft != null && draft.key == saved.key && !string.IsNullOrEmpty(draft.module) && draft.text != null)
                    _drafts.Add(new DraftRecord { key = key, module = draft.module, text = draft.text });
        }

        private bool NameTaken(string key)
        {
            foreach (SavedProject saved in _projects)
                if (Documents.IsDocument(saved.key) && string.Equals(Documents.NameOf(saved.key), Documents.NameOf(key), StringComparison.OrdinalIgnoreCase))
                    return true;
            return false;
        }

        private List<string> ProjectKeysAnd(string key) => new List<string>(ProjectKeys()) { key };

        private static bool IsWhole(SavedProject saved) => saved != null && !string.IsNullOrEmpty(saved.key) && saved.project != null;

        /// <summary>Whether a circuit has nothing in it, as MY CIRCUIT has until something is built there.</summary>
        private static bool IsBlank(ProjectRecord record)
        {
            Project project = record.ToProject(new List<string>());
            return project != null && project.Modules.Count == 1 && !project.TopModule.IsWritten && project.TopModule.Parts.Count == 0;
        }
    }
}
