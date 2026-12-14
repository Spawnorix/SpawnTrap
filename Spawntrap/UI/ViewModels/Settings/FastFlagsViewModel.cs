using System.Collections.ObjectModel;
using System.Windows;
using System.Windows.Input;

using CommunityToolkit.Mvvm.Input;

namespace Spawntrap.UI.ViewModels.Settings
{
    public class FlagEntry : NotifyPropertyChangedViewModel
    {
        private readonly FastFlagsViewModel _owner;
        private string _value;

        public FlagEntry(FastFlagsViewModel owner, string name, string value)
        {
            _owner = owner;
            Name = name;
            _value = value;
        }

        public string Name { get; }

        public string Value
        {
            get => _value;
            set
            {
                string? normal = FastFlagManager.NormalizeValue(Name, value ?? "", out string? problem);
                if (normal is null)
                {
                    _owner.ShowProblem(problem!);
                }
                else
                {
                    _value = normal;
                    App.FastFlags.SetValue(Name, normal);
                    _owner.ShowProblem(null);
                }
                OnPropertyChanged(nameof(Value));
            }
        }

        public ICommand RemoveCommand => new RelayCommand(() => _owner.Remove(this));
    }

    public class FastFlagsViewModel : NotifyPropertyChangedViewModel
    {
        public FastFlagsViewModel()
        {
            foreach (var pair in App.FastFlags.Prop.Where(x => FastFlagManager.AllowedName(x.Key) is not null).OrderBy(x => x.Key, StringComparer.OrdinalIgnoreCase))
                Flags.Add(new FlagEntry(this, pair.Key, pair.Value?.ToString() ?? ""));
        }

        public bool UseFastFlagManager
        {
            get => App.Settings.Prop.UseFastFlagManager;
            set
            {
                App.Settings.Prop.UseFastFlagManager = value;
                OnPropertyChanged(nameof(UseFastFlagManager));
            }
        }

        public ObservableCollection<FlagEntry> Flags { get; } = new();

        public Visibility NoFlagsVisibility => Flags.Count == 0 ? Visibility.Visible : Visibility.Collapsed;

        public string NewName { get; set; } = "";

        public string NewValue { get; set; } = "";

        public string? Problem { get; private set; }

        public Visibility ProblemVisibility => String.IsNullOrEmpty(Problem) ? Visibility.Collapsed : Visibility.Visible;

        public void ShowProblem(string? problem)
        {
            Problem = problem;
            OnPropertyChanged(nameof(Problem));
            OnPropertyChanged(nameof(ProblemVisibility));
        }

        public ICommand AddCommand => new RelayCommand(Add);

        private void Add()
        {
            if (String.IsNullOrWhiteSpace(NewName))
            {
                ShowProblem("Type a flag name.");
                return;
            }

            string? name = FastFlagManager.AllowedName(NewName);
            if (name is null)
            {
                ShowProblem($"Roblox doesn't allow \"{NewName.Trim()}\", so it wouldn't do anything. Only flags on Roblox's allowlist work.");
                return;
            }

            string? value = FastFlagManager.NormalizeValue(name, NewValue, out string? problem);
            if (value is null)
            {
                ShowProblem(problem);
                return;
            }

            App.FastFlags.SetValue(name, value);

            var existing = Flags.FirstOrDefault(x => x.Name == name);
            if (existing is not null)
                Flags.Remove(existing);

            int index = 0;
            while (index < Flags.Count && String.Compare(Flags[index].Name, name, StringComparison.OrdinalIgnoreCase) < 0)
                index++;
            Flags.Insert(index, new FlagEntry(this, name, value));

            NewName = "";
            NewValue = "";
            OnPropertyChanged(nameof(NewName));
            OnPropertyChanged(nameof(NewValue));
            OnPropertyChanged(nameof(NoFlagsVisibility));
            ShowProblem(null);
        }

        public void Remove(FlagEntry entry)
        {
            App.FastFlags.SetValue(entry.Name, null);
            Flags.Remove(entry);
            OnPropertyChanged(nameof(NoFlagsVisibility));
        }

        public ICommand RemoveAllCommand => new RelayCommand(RemoveAll);

        private void RemoveAll()
        {
            if (Flags.Count == 0)
                return;

            if (Frontend.ShowMessageBox("Remove all your flags?", MessageBoxImage.Question, MessageBoxButton.YesNo) != MessageBoxResult.Yes)
                return;

            foreach (var entry in Flags.ToList())
                App.FastFlags.SetValue(entry.Name, null);

            Flags.Clear();
            OnPropertyChanged(nameof(NoFlagsVisibility));
        }
    }
}
