using System;
using System.Collections;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Input;
using System.Xml;
using System.Xml.Linq;
using GalaSoft.MvvmLight;
using GalaSoft.MvvmLight.CommandWpf;
using Microsoft.Win32;
using Ookii.Dialogs.Wpf;
using TpacTool.Lib;
using TpacTool.IO;
using CommonServiceLocator;

namespace TpacTool
{
	/// <summary>
	/// Holds the export selection independently from the tree's current selection.
	/// This lets users change tabs or make another selection without losing queued assets.
	/// </summary>
	public sealed partial class SelectedItemsViewModel : ViewModelBase
	{
		private const int MaxReferenceDepth = 6;
		private const int MaxReferencingElements = 1000;

		private readonly VistaFolderBrowserDialog _folderDialog;
		private readonly List<AssetItem> _pinnedAssets = new List<AssetItem>();
		private readonly List<AssetItem> _transientAssets = new List<AssetItem>();
		private string _saveLocation;
		private string _assetPackagesFolder;
		private string _progressText = string.Empty;
		private bool _isBusy;
		private readonly Dictionary<string, List<string>> _physicsReferences = new Dictionary<string, List<string>>(StringComparer.OrdinalIgnoreCase);
		public string SourceFolder
        {
            get => Properties.Settings.Default.ExportSourceFolder;
            set
            {
                if (Properties.Settings.Default.ExportSourceFolder == value) return;
                Properties.Settings.Default.ExportSourceFolder = value ?? string.Empty;
                RaisePropertyChanged(nameof(SourceFolder));
            }
        }
		public bool IncludeTextureSources { get; set; }

		public ObservableCollection<SelectedAssetEntry> Items { get; } = new ObservableCollection<SelectedAssetEntry>();

		public string SaveLocation
		{
			get => _saveLocation;
			private set
			{
				if (_saveLocation == value)
					return;
				_saveLocation = value;
				RaisePropertyChanged(nameof(SaveLocation));
				RaiseCommandState();
			}
		}

		public string SaveLocationDisplay => string.IsNullOrEmpty(SaveLocation) ? "No save location selected" : SaveLocation;

		public string ProgressText
		{
			get => _progressText;
			private set
			{
				if (_progressText == value)
					return;
				_progressText = value ?? string.Empty;
				RaisePropertyChanged(nameof(ProgressText));
			}
		}

		public bool IsBusy
		{
			get => _isBusy;
			private set
			{
				if (_isBusy == value)
					return;
				_isBusy = value;
				RaisePropertyChanged(nameof(IsBusy));
				RaiseCommandState();
			}
		}

		public ICommand SelectSaveLocationCommand { get; }
		public ICommand ExportAllWithDependenciesCommand { get; }
		public ICommand ExportAsSingleTpacCommand { get; }
		public ICommand GetXmlDefinitionsCommand { get; }
		public ICommand RemoveSelectedItemsCommand { get; }
		public ICommand ClearCommand { get; }

		public SelectedItemsViewModel()
		{
			_folderDialog = new VistaFolderBrowserDialog
			{
				Description = "Select the folder where exported assets and XML definitions will be saved",
				UseDescriptionForTitle = true,
				ShowNewFolderButton = true
			};

			SelectSaveLocationCommand = new RelayCommand(SelectSaveLocation);
			ExportAllWithDependenciesCommand = new RelayCommand(ExportAllWithDependencies, CanExport);
			ExportAsSingleTpacCommand = new RelayCommand(ExportAsSingleTpac, CanExport);
			GetXmlDefinitionsCommand = new RelayCommand(GetXmlDefinitions, CanExport);
			RemoveSelectedItemsCommand = new RelayCommand<object>(RemoveSelectedItems);
			ClearCommand = new RelayCommand(Clear, () => Items.Count > 0);
			InitializeLists();
		}

		private bool CanExport()
		{
			return !IsBusy && Items.Count > 0 && !string.IsNullOrWhiteSpace(SaveLocation);
		}

		private void SelectSaveLocation()
		{
			if (_folderDialog.ShowDialog() != true)
				return;

			SaveLocation = _folderDialog.SelectedPath;
			RaisePropertyChanged(nameof(SaveLocationDisplay));
		}

		public void SetTransientSelection(IEnumerable<AssetItem> assets)
		{
			_transientAssets.Clear();
			var selection = assets?.Where(asset => asset != null).ToList() ?? new List<AssetItem>();
			if (selection.Count > 1)
				foreach (var asset in selection)
					AddUnique(_transientAssets, asset);
			RefreshItems();
		}

		public void ClearTransientSelection()
		{
			if (_transientAssets.Count == 0)
				return;
			_transientAssets.Clear();
			RefreshItems();
		}

		public void PinAssets(IEnumerable<AssetItem> assets)
		{
			if (assets == null)
				return;

			foreach (var asset in assets)
				if (asset != null)
					AddUnique(_pinnedAssets, asset);
			RefreshItems();
		}

		private void RefreshItems()
		{
			Items.Clear();
			foreach (var asset in _pinnedAssets)
				Items.Add(new SelectedAssetEntry(asset));
			foreach (var asset in _transientAssets)
				if (!_pinnedAssets.Any(pinned => SameAsset(pinned, asset)))
					Items.Add(new SelectedAssetEntry(asset));
			RaiseCommandState();
			CacheSelection();
		}

		private static void AddUnique(ICollection<AssetItem> assets, AssetItem asset)
		{
			if (!assets.Any(existing => SameAsset(existing, asset)))
				assets.Add(asset);
		}

		private static bool SameAsset(AssetItem left, AssetItem right)
		{
			return ReferenceEquals(left, right) ||
				(left != null && right != null && left.Guid != Guid.Empty && left.Guid == right.Guid);
		}

		private void RemoveSelectedItems(object parameter)
		{
			var listBox = parameter as System.Windows.Controls.ListBox;
			if (listBox == null)
				return;
			RemoveSelectedItemsForView(listBox);
		}

		public void RemoveSelectedItemsForView(System.Windows.Controls.ListBox listBox)
		{
			if (listBox == null)
				return;

			var selected = listBox.SelectedItems.Cast<SelectedAssetEntry>().ToList();
			foreach (var item in selected)
			{
				_pinnedAssets.RemoveAll(asset => SameAsset(asset, item.Asset));
				_transientAssets.RemoveAll(asset => SameAsset(asset, item.Asset));
			}
			RefreshItems();
		}

		private void Clear()
		{
			_pinnedAssets.Clear();
			_transientAssets.Clear();
			RefreshItems();
		}

		public void Reset()
		{
			_cacheReady = false;
			Clear();
			_physicsReferences.Clear();
			SaveLocation = null;
			RaisePropertyChanged(nameof(SaveLocationDisplay));
		}

		public void SetAssetPackagesFolder(string path)
		{
			_assetPackagesFolder = path;
		}

		private void RaiseCommandState()
		{
			RaisePropertyChanged(nameof(SaveLocationDisplay));
			CommandManager.InvalidateRequerySuggested();
		}

		private void ExportAllWithDependencies()
		{
			ExportAssets(Items.Select(item => item.Asset), SaveLocation, true);
		}

		public void ExportAssetsToFolder(IEnumerable<AssetItem> roots, bool dependencies = true)
		{
			if (IsBusy || _folderDialog.ShowDialog() != true) return;
			ExportAssets(roots, _folderDialog.SelectedPath, dependencies);
		}

		public void ExportAssetToFile(AssetItem asset, string path)
		{
			if (!IsBusy) ExportAssets(new[] { asset }, Path.GetDirectoryName(path), false, path);
		}

		private async void ExportAssets(IEnumerable<AssetItem> roots, string directory, bool dependencies,
			string singlePackagePath = null)
		{
			try
			{
				IsBusy = true;
				var warnings = new List<string>();
				var selected = roots.Where(asset => asset != null).Distinct().ToList();
				var loaded = ServiceLocator.Current.GetInstance<MainViewModel>().AssetManager.LoadedAssets.ToList();
				var physics = new Dictionary<string, List<string>>(_physicsReferences, StringComparer.OrdinalIgnoreCase);
				var sourceFolder = SourceFolder;
				Properties.Settings.Default.Save();
				var includeTextureSources = IncludeTextureSources;
				var sourcesExported = false;
				ProgressText = "Exporting assets and texture sources...";
				var assets = await Task.Run(() =>
				{
					var collected = AssetExport.CollectDependencies(selected, loaded, physics, warnings, dependencies);
					sourcesExported = AssetExport.Export(collected, directory, sourceFolder, warnings, singlePackagePath, includeTextureSources);
					return collected;
				});
				var message = $"Exported {assets.Count} asset(s).\n\nSaved to:\n{directory}";
				if (sourcesExported) message += "\n\n" + AssetExport.TextureImportInstructions;
				if (warnings.Count > 0)
				{
					var warningPath = Path.Combine(directory, "ExportWarnings.txt");
					File.WriteAllLines(warningPath, warnings.Distinct());
					message += $"\n\nExport notes and warnings: {warningPath}";
				}
				MessengerInstance.Send($"Exported {assets.Count} asset(s)", MainViewModel.StatusEvent);
				MessageBox.Show(message, "Export Complete", MessageBoxButton.OK,
					warnings.Count > 0 ? MessageBoxImage.Warning : MessageBoxImage.Information);
			}
			catch (Exception ex) { ShowError("Export", ex); }
			finally { ProgressText = string.Empty; IsBusy = false; }
		}

		private void ExportAsSingleTpac()
		{
			ExportAssets(Items.Select(item => item.Asset), SaveLocation, false,
				Path.Combine(SaveLocation, "selected_assets.tpac"));
		}

		private async void GetXmlDefinitions()
		{
			var files = SelectXmlFiles();
			if (files.Count == 0)
				return;

			var selectedNames = Items.Select(item => item.Asset.Name).ToList();
			var saveLocation = SaveLocation;
			IsBusy = true;
			ProgressText = $"Items Scanned 0/{selectedNames.Count}";
			try
			{
				var completion = await Task.Run(() => BuildXmlDefinitionReport(files, selectedNames, saveLocation,
					(current, total) => Application.Current.Dispatcher.Invoke(
						new Action(() => ProgressText = $"Items Scanned {current}/{total}"))));

				foreach (var item in completion.Report.Items)
					_physicsReferences[item.ItemName] = AssetExport.PhysicsNames(item.Elements.SelectMany(element =>
						new[] { element.Element }.Concat(element.ReferencingElements.Select(reference => reference.Element)))).ToList();

				if (completion.Warnings.Count > 0)
					MessageBox.Show(string.Join("\n\n", completion.Warnings), "XML Scan Warnings",
						MessageBoxButton.OK, MessageBoxImage.Warning);

				MessengerInstance.Send($"Saved XML definitions for {completion.ItemCount} selected item(s)", MainViewModel.StatusEvent);
				MessageBox.Show($"Saved XML definitions for {completion.ItemCount} selected item(s).\n\nSaved to:\n{completion.OutputPath}",
					"XML Scan Complete", MessageBoxButton.OK, MessageBoxImage.Information);
			}
			catch (Exception ex)
			{
				ShowError("Get XML definitions", ex);
			}
			finally
			{
				ProgressText = string.Empty;
				IsBusy = false;
			}
		}

		private static XmlScanCompletion BuildXmlDefinitionReport(IReadOnlyList<string> files,
			IReadOnlyList<string> selectedNames, string saveLocation, Action<int, int> reportProgress)
		{
			var warnings = new List<string>();
			var documents = new List<XmlDocumentRecord>();
			foreach (var file in files)
			{
				try
				{
					documents.Add(LoadDocument(file));
				}
				catch (Exception ex)
				{
					warnings.Add($"Could not read {file}: {ex.Message}");
				}
			}

			var records = documents.SelectMany(document => document.Document.Elements()
				.SelectMany(root => EnumerateRecords(root, document.FilePath))).ToList();
			var output = new XmlDefinitionReport
			{
				GeneratedAtUtc = DateTime.UtcNow.ToString("o", CultureInfo.InvariantCulture),
				SearchedFiles = files.ToList(),
				Items = new List<XmlItemReport>()
			};

			for (var index = 0; index < selectedNames.Count; index++)
			{
				var selectedName = selectedNames[index];
				var report = new XmlItemReport { ItemName = selectedName, Elements = new List<XmlElementReport>() };
				foreach (var record in records.Where(record => ContainsValue(record.Element, selectedName)))
				{
					var definition = CreateElementReport(record, selectedName);
					if (report.Elements.Any(existing => existing.FileName == definition.FileName && existing.LineNumber == definition.LineNumber))
						continue;
					definition.ReferencingElements = FindReferencingElements(definition, records);
					report.Elements.Add(definition);
				}
				output.Items.Add(report);
				reportProgress?.Invoke(index + 1, selectedNames.Count);
			}

			var serializer = new System.Web.Script.Serialization.JavaScriptSerializer { MaxJsonLength = int.MaxValue };
			var json = FormatJson(serializer.Serialize(output));
			var outputPath = Path.Combine(saveLocation, "ItemDefinitions.json");
			File.WriteAllText(outputPath, json, new UTF8Encoding(false));
			var yamlPath = Path.Combine(saveLocation, "ItemDefinitions.yaml");
			File.WriteAllText(yamlPath, FormatYaml(output), new UTF8Encoding(false));
			return new XmlScanCompletion(outputPath, output.Items.Count, warnings, output);
		}

		private List<string> SelectXmlFiles()
		{
			var result = new List<string>();
			var dialog = new OpenFileDialog
			{
				Filter = "XML files (*.xml)|*.xml|All files (*.*)|*.*",
				Multiselect = true,
				CheckFileExists = true,
				Title = "Select XML files to search"
			};
			var parentFolder = GetAssetPackagesParentFolder();
			if (!string.IsNullOrEmpty(parentFolder) && Directory.Exists(parentFolder))
				dialog.InitialDirectory = parentFolder;

			while (dialog.ShowDialog() == true)
			{
				foreach (var file in dialog.FileNames)
					if (!result.Contains(file, StringComparer.OrdinalIgnoreCase))
						result.Add(file);

				if (MessageBox.Show("Select XML files from another folder?", "XML file selection",
					MessageBoxButton.YesNo, MessageBoxImage.Question, MessageBoxResult.No) != MessageBoxResult.Yes)
					break;
			}
			return result;
		}

		private string GetAssetPackagesParentFolder()
		{
			if (string.IsNullOrWhiteSpace(_assetPackagesFolder))
				return null;

			try
			{
				var assetPackagesDirectory = new DirectoryInfo(_assetPackagesFolder);
				return assetPackagesDirectory.Parent?.FullName;
			}
			catch (ArgumentException)
			{
				return null;
			}
		}

		private static XmlDocumentRecord LoadDocument(string path)
		{
			var document = XDocument.Load(path, LoadOptions.PreserveWhitespace | LoadOptions.SetLineInfo);
			return new XmlDocumentRecord(path, document);
		}

		private static string FormatJson(string json)
		{
			if (string.IsNullOrEmpty(json))
				return json;

			// JavaScriptSerializer escapes XML characters and non-ASCII characters as
			// unicode sequences (for example, \u003c). Those escapes are valid JSON,
			// but make the XML difficult to read or copy into an XML file. Decode only
			// unicode escapes; quotes, backslashes, and newlines must remain escaped so
			// the resulting report stays valid JSON.
			json = System.Text.RegularExpressions.Regex.Replace(json, @"\\u([0-9a-fA-F]{4})",
				match => ((char)Convert.ToInt32(match.Groups[1].Value, 16)).ToString());

			var result = new StringBuilder(json.Length + 1024);
			var indent = 0;
			var inString = false;
			var escaped = false;
			foreach (var character in json)
			{
				if (inString)
				{
					result.Append(character);
					if (escaped)
						escaped = false;
					else if (character == '\\')
						escaped = true;
					else if (character == '"')
						inString = false;
					continue;
				}

				switch (character)
				{
					case '"':
						inString = true;
						result.Append(character);
						break;
					case '{':
					case '[':
						result.Append(character).AppendLine();
						indent++;
						AppendIndent(result, indent);
						break;
					case '}':
					case ']':
						result.AppendLine();
						indent = Math.Max(0, indent - 1);
						AppendIndent(result, indent);
						result.Append(character);
						break;
					case ',':
						result.Append(character).AppendLine();
						AppendIndent(result, indent);
						break;
					case ':':
						result.Append(": ");
						break;
					default:
						if (!char.IsWhiteSpace(character))
							result.Append(character);
						break;
				}
			}
			return result.ToString();
		}

		private static void AppendIndent(StringBuilder builder, int indent)
		{
			builder.Append(' ', indent * 2);
		}

		private static string FormatYaml(XmlDefinitionReport report)
		{
			var yaml = new StringBuilder();
			yaml.AppendLine("GeneratedAtUtc: " + YamlQuote(report.GeneratedAtUtc));
			yaml.AppendLine("SearchedFiles:");
			foreach (var file in report.SearchedFiles ?? new List<string>())
				yaml.AppendLine("  - " + YamlPath(file));

			yaml.AppendLine("Items:");
			foreach (var item in report.Items ?? new List<XmlItemReport>())
			{
				yaml.AppendLine("  - ItemName: " + YamlQuote(item.ItemName));
				yaml.AppendLine("    Elements:");
				foreach (var element in item.Elements ?? new List<XmlElementReport>())
				{
					yaml.AppendLine("      - FileName: " + YamlPath(element.FileName));
					yaml.AppendLine("        LineNumber: " + element.LineNumber);
					yaml.AppendLine("        MatchingValue: " + YamlQuote(element.MatchingValue));
					AppendYamlBlock(yaml, "        Element", element.Element, 10);
					yaml.AppendLine("        ReferencingElements:");
					foreach (var reference in element.ReferencingElements ?? new List<XmlReferenceReport>())
					{
						yaml.AppendLine("          - ReferencedId: " + YamlQuote(reference.ReferencedId));
						yaml.AppendLine("            FileName: " + YamlPath(reference.FileName));
						yaml.AppendLine("            LineNumber: " + reference.LineNumber);
						AppendYamlBlock(yaml, "            Element", reference.Element, 14);
					}
				}
			}
			return yaml.ToString();
		}

		private static void AppendYamlBlock(StringBuilder yaml, string propertyName, string value, int contentIndent)
		{
			yaml.AppendLine(propertyName + ": |");
			var lines = (value ?? string.Empty).Replace("\r\n", "\n").Replace('\r', '\n').Split('\n');
			foreach (var line in lines)
				yaml.AppendLine(new string(' ', contentIndent) + line);
		}

		private static string YamlQuote(string value)
		{
			return "'" + (value ?? string.Empty).Replace("'", "''") + "'";
		}

		private static string YamlPath(string value)
		{
			// Backslashes are literal characters in a YAML plain scalar.
			return value ?? string.Empty;
		}

		private static IEnumerable<XmlRecord> EnumerateRecords(XElement root, string filePath)
		{
			foreach (var element in root.DescendantsAndSelf())
				yield return new XmlRecord(element, filePath);
		}

		private static bool ContainsValue(XElement element, string value)
		{
			// A reference is valid only when the complete value of an attribute or
			// text field matches. Substring matching incorrectly treats IDs such as
			// "vs_broigne_with_armpads" as references to "vs_broigne".
			return element.Attributes().Any(attribute => IsExactValue(attribute.Value, value)) ||
				element.Nodes().OfType<XText>().Any(text => IsExactValue(text.Value, value));
		}

		private static bool IsExactValue(string source, string value)
		{
			return string.Equals(source?.Trim(), value?.Trim(), StringComparison.OrdinalIgnoreCase);
		}

		private static XmlElementReport CreateElementReport(XmlRecord record, string selectedName)
		{
			var element = record.Element;
			// A property node such as <mesh>horse_brown</mesh> is represented by
			// its containing record, when one is available.
			var propertyName = element.Name.LocalName;
			var isPropertyElement = propertyName.Equals("id", StringComparison.OrdinalIgnoreCase) ||
				propertyName.Equals("mesh", StringComparison.OrdinalIgnoreCase) ||
				propertyName.Equals("model", StringComparison.OrdinalIgnoreCase) ||
				propertyName.Equals("material", StringComparison.OrdinalIgnoreCase) ||
				propertyName.Equals("texture", StringComparison.OrdinalIgnoreCase) ||
				propertyName.Equals("reference", StringComparison.OrdinalIgnoreCase) ||
				propertyName.Equals("value", StringComparison.OrdinalIgnoreCase);
			if (element.Parent != null && ((element.Attributes().Count() == 0 && !element.Elements().Any()) || isPropertyElement))
				element = element.Parent;

			return new XmlElementReport
			{
				FileName = record.FileName,
				LineNumber = GetLineNumber(element),
				Element = FormatXml(element),
				MatchingValue = selectedName,
				ReferencingElements = new List<XmlReferenceReport>()
			};
		}

		private static string FormatXml(XElement element)
		{
			// The source documents are loaded with PreserveWhitespace so line numbers
			// remain accurate. Parse a clean copy for output so existing one-line or
			// inconsistent whitespace does not carry into the report.
			var cleanElement = XElement.Parse(element.ToString(SaveOptions.DisableFormatting), LoadOptions.None);
			return cleanElement.ToString(SaveOptions.None);
		}

		private static List<XmlReferenceReport> FindReferencingElements(XmlElementReport definition, List<XmlRecord> records)
		{
			var result = new List<XmlReferenceReport>();
			var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
			var visitedKeys = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
			var queued = new Queue<KeyDepth>();
			// The initial definition may contain nested IDs belonging to unrelated
			// children (for example, a CraftingPiece contains Material IDs). Start
			// recursion only from the definition element's own ID.
			foreach (var key in ExtractIds(definition.Element, true))
				if (visitedKeys.Add(key))
					queued.Enqueue(new KeyDepth(key, 0));

			while (queued.Count > 0 && result.Count < MaxReferencingElements)
			{
				var current = queued.Dequeue();
				foreach (var record in records)
				{
					// References are followed through explicit id attributes only. Other
					// fields such as mesh, name, material, or text can describe a related
					// asset without actually referencing its XML ID.
					if (!ContainsIdValue(record.Element, current.Key))
						continue;
					var report = CreateElementReport(record, current.Key);
					var identity = report.FileName + "|" + report.LineNumber + "|" + report.Element;
					if (report.FileName == definition.FileName && report.LineNumber == definition.LineNumber || !seen.Add(identity))
						continue;

					result.Add(new XmlReferenceReport
					{
						ReferencedId = current.Key,
						FileName = report.FileName,
						LineNumber = report.LineNumber,
						Element = report.Element
					});

					if (current.Depth < MaxReferenceDepth)
						// Continue recursion only from the referenced result's root ID;
						// never use IDs belonging to nested child elements.
						foreach (var id in ExtractIds(report.Element, true))
							if (visitedKeys.Add(id))
								queued.Enqueue(new KeyDepth(id, current.Depth + 1));
					if (result.Count >= MaxReferencingElements)
						break;
				}
			}
			return result;
		}

		private static bool ContainsIdValue(XElement element, string value)
		{
			return element.Attributes().Any(attribute =>
				attribute.Name.LocalName.Equals("id", StringComparison.OrdinalIgnoreCase) &&
				IsExactValue(attribute.Value, value));
		}

		private static IEnumerable<string> ExtractIds(string xml, bool rootOnly)
		{
			XElement element;
			try { element = XElement.Parse(xml, LoadOptions.PreserveWhitespace); }
			catch { yield break; }

			var elements = rootOnly ? new[] { element } : element.DescendantsAndSelf();
			foreach (var attribute in elements.Attributes()
				.Where(attribute => attribute.Name.LocalName.Equals("id", StringComparison.OrdinalIgnoreCase)))
				if (!string.IsNullOrWhiteSpace(attribute.Value))
					yield return attribute.Value;

			if (rootOnly)
				 yield break;

			foreach (var child in element.Descendants().Where(child =>
				child.Name.LocalName.Equals("id", StringComparison.OrdinalIgnoreCase)))
				if (!child.Elements().Any() && !string.IsNullOrWhiteSpace(child.Value))
					yield return child.Value;
		}

		private static int GetLineNumber(XElement element)
		{
			return (element as IXmlLineInfo)?.HasLineInfo() == true ? ((IXmlLineInfo)element).LineNumber : 0;
		}

		private void ShowError(string operation, Exception ex)
		{
			MessageBox.Show(ex.Message, operation + " failed", MessageBoxButton.OK, MessageBoxImage.Error);
		}

		public sealed class SelectedAssetEntry
		{
			public AssetItem Asset { get; }
			public string Name => Asset.Name;
			public string Type => ExportListLibrary.TypeCode(Asset);

			public SelectedAssetEntry(AssetItem asset) { Asset = asset; }
		}

		private sealed class XmlDocumentRecord
		{
			public string FilePath { get; }
			public XDocument Document { get; }
			public XmlDocumentRecord(string filePath, XDocument document) { FilePath = filePath; Document = document; }
		}

		private sealed class XmlRecord
		{
			public XElement Element { get; }
			public string FileName { get; }
			public XmlRecord(XElement element, string fileName) { Element = element; FileName = fileName; }
		}

		private sealed class KeyDepth
		{
			public string Key { get; }
			public int Depth { get; }
			public KeyDepth(string key, int depth) { Key = key; Depth = depth; }
		}

		private sealed class XmlScanCompletion
		{
			public string OutputPath { get; }
			public int ItemCount { get; }
			public List<string> Warnings { get; }

			public XmlDefinitionReport Report { get; }

			public XmlScanCompletion(string outputPath, int itemCount, List<string> warnings, XmlDefinitionReport report)
			{
				Report = report;
				OutputPath = outputPath;
				ItemCount = itemCount;
				Warnings = warnings;
			}
		}

		public sealed class XmlDefinitionReport
		{
			public string GeneratedAtUtc { get; set; }
			public List<string> SearchedFiles { get; set; }
			public List<XmlItemReport> Items { get; set; }
		}

		public sealed class XmlItemReport
		{
			public string ItemName { get; set; }
			public List<XmlElementReport> Elements { get; set; }
		}

		public sealed class XmlElementReport
		{
			public string FileName { get; set; }
			public int LineNumber { get; set; }
			public string MatchingValue { get; set; }
			public string Element { get; set; }
			public List<XmlReferenceReport> ReferencingElements { get; set; }
		}

		public sealed class XmlReferenceReport
		{
			public string ReferencedId { get; set; }
			public string FileName { get; set; }
			public int LineNumber { get; set; }
			public string Element { get; set; }
		}
	}
}
