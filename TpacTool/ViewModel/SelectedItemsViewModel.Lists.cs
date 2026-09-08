using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.IO;
using System.Linq;
using System.Windows.Input;
using CommonServiceLocator;
using GalaSoft.MvvmLight.CommandWpf;
using Microsoft.Win32;
using TpacTool.IO;
using TpacTool.Lib;

namespace TpacTool
{
    public sealed partial class SelectedItemsViewModel
    {
        private ExportListLibrary _listLibrary;
        private bool _cacheReady;
        private bool _suspendCache;
        private string _listName = "";
        private string _listText = "";
        private string _listStatus = "";
        public ObservableCollection<string> SavedListNames { get; } = new ObservableCollection<string>();
        public string ListName
        {
            get => _listName;
            set
            {
                _listName = value ?? "";
                RaisePropertyChanged(nameof(ListName));
                if (_listLibrary != null && _listLibrary.Lists.TryGetValue(_listName, out var text)) ListText = text;
            }
        }
        public string ListText { get => _listText; set { _listText = value ?? ""; RaisePropertyChanged(nameof(ListText)); } }
        public string ListStatus { get => _listStatus; private set { _listStatus = value; RaisePropertyChanged(nameof(ListStatus)); } }
        public ICommand SaveListCommand { get; private set; }
        public ICommand DeleteListCommand { get; private set; }
        public ICommand UseCurrentListCommand { get; private set; }
        public ICommand ImportListFileCommand { get; private set; }
        public ICommand AddListCommand { get; private set; }
        public ICommand ReplaceListCommand { get; private set; }

        private void InitializeLists()
        {
            SaveListCommand = new RelayCommand(SaveNamedList, () => !IsBusy && _listLibrary != null && !string.IsNullOrWhiteSpace(ListName));
            DeleteListCommand = new RelayCommand(DeleteNamedList, () => !IsBusy && _listLibrary != null && _listLibrary.Lists.ContainsKey(ListName));
            UseCurrentListCommand = new RelayCommand(() => ListText = ExportListLibrary.Format(Items.Select(i => i.Asset)), () => !IsBusy);
            ImportListFileCommand = new RelayCommand(ImportListFile, () => !IsBusy);
            AddListCommand = new RelayCommand(() => ApplyList(false), () => !IsBusy);
            ReplaceListCommand = new RelayCommand(() => ApplyList(true), () => !IsBusy);
            try
            {
                _listLibrary = new ExportListLibrary(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "TpacTool", "ExportLists.xml"));
                RefreshListNames();
                ListName = string.Empty;
            }
            catch (Exception ex) { ListStatus = "Could not load saved lists: " + ex.Message; }
        }

        private void RefreshListNames()
        {
            SavedListNames.Clear();
            foreach (var name in _listLibrary.Lists.Keys.OrderBy(n => n)) SavedListNames.Add(name);
        }

        private void SaveNamedList()
        {
            var name = ListName.Trim();
            var hadPrevious = _listLibrary.Lists.TryGetValue(name, out var previous);
            try
            {
                _listLibrary.Lists[name] = ListText;
                _listLibrary.Save();
                RefreshListNames();
                ListName = name;
                ListStatus = "Saved: " + name;
            }
            catch (Exception ex)
            {
                if (hadPrevious) _listLibrary.Lists[name] = previous; else _listLibrary.Lists.Remove(name);
                ListStatus = "Could not save list: " + ex.Message;
            }
        }

        private void DeleteNamedList()
        {
            var name = ListName;
            var previous = _listLibrary.Lists[name];
            try
            {
                _listLibrary.Lists.Remove(name);
                _listLibrary.Save();
                RefreshListNames();
                ListName = "";
                ListStatus = "Deleted: " + name;
            }
            catch (Exception ex) { _listLibrary.Lists[name] = previous; ListStatus = "Could not delete list: " + ex.Message; }
        }

        private void ImportListFile()
        {
            var dialog = new OpenFileDialog { Title = "Import asset list", Filter = "Asset lists|*.txt;*.tsv;*.csv|All files|*.*" };
            if (dialog.ShowDialog() != true) return;
            try
            {
                // Read first so a failed import leaves the editor untouched.
                var text = File.ReadAllText(dialog.FileName);
                ListName = Path.GetFileNameWithoutExtension(dialog.FileName);
                ListText = text;
                ListStatus = "List opened. Choose Add or Replace to select its assets; Save list keeps it in the library.";
            }
            catch (Exception ex) { ListStatus = "Could not import list: " + ex.Message; }
        }

        private void ApplyList(bool replace)
        {
            try
            {
                var assets = ServiceLocator.Current.GetInstance<MainViewModel>().AssetManager?.LoadedAssets ?? Enumerable.Empty<AssetItem>();
                var issues = new List<string>();
                var found = ExportListLibrary.Resolve(ListText, assets, issues);
                // An entirely invalid/missing list must not erase a working selection.
                if (found.Count == 0)
                {
                    ListStatus = "No matching assets; export list unchanged.\n" + string.Join("\n", issues);
                    return;
                }
                _suspendCache = true;
                try { if (replace) Clear(); PinAssets(found); }
                finally { _suspendCache = false; }
                _cacheReady = true;
                ListStatus = "Matched " + found.Count + " asset(s)." + (issues.Count == 0 ? "" : "\n" + string.Join("\n", issues));
                CacheSelection();
            }
            catch (Exception ex) { ListStatus = "Could not select list: " + ex.Message; }
        }

        private void CacheSelection()
        {
            if (!_cacheReady || _suspendCache || _listLibrary == null) return;
            var previous = _listLibrary.Current;
            try
            {
                var text = ExportListLibrary.Format(Items.Select(i => i.Asset));
                if (_listLibrary.Current == text) return;
                _listLibrary.Current = text;
                _listLibrary.Save();
            }
            catch (Exception ex) { _listLibrary.Current = previous; ListStatus = "Could not cache export list: " + ex.Message; }
        }

        public void RestoreCachedList(IEnumerable<AssetItem> assets)
        {
            if (_listLibrary == null) return;
            _suspendCache = true;
            try
            {
                var issues = new List<string>();
                var found = ExportListLibrary.Resolve(_listLibrary.Current, assets, issues);
                PinAssets(found);
                if (found.Count > 0 || issues.Count > 0)
                    ListStatus = "Restored " + found.Count + " cached asset(s)." + (issues.Count == 0 ? "" : "\n" + string.Join("\n", issues));
            }
            finally { _suspendCache = false; _cacheReady = true; }
        }
    }
}
