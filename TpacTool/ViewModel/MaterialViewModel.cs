using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using System.Windows.Input;
using GalaSoft.MvvmLight;
using GalaSoft.MvvmLight.Command;
using Microsoft.Win32;
using CommonServiceLocator;
using Ookii.Dialogs.Wpf;
using TpacTool.IO;
using TpacTool.Lib;
using TpacTool.Properties;

namespace TpacTool
{
	public class MaterialViewModel : ViewModelBase
	{
		internal static readonly string[] _preferredFormatItems = new[]
		{
			Resources.Material_Export_PreferredFormat_Any,
			Resources.Material_Export_PreferredFormat_Png,
			Resources.Material_Export_PreferredFormat_Dds
		};

		private VistaFolderBrowserDialog _saveFilesDialog;

		private TextureSlotItem[] _emptyTextureSlotItems;
		private bool _showEmptySlots = false;
		private Texture _selectedTexture;
		private int _selectedTextureIndex = -1;
		private IReadOnlyList<AssetItem> _selectedAssets = new List<AssetItem>();

		public string[] ClampItems { private set; get; } = TextureViewModel._clampItems;

		public string[] ChannelItems { private set; get; } = TextureViewModel._channelItems;

		public string[] PreferredFormatItems => _preferredFormatItems;

		public int PreferredFormat { set; get; } = 0;

		public Texture SelectedTexture
		{
			private set
			{
				_selectedTexture = value;
				MessengerInstance.Send(_selectedTexture, OglPreviewViewModel.PreviewTextureEvent);
			}
			get => _selectedTexture;
		}

		public Material Asset { private set; get; }

		public bool ShowExportButton
		{
			get
			{
				if (Asset == null)
					return false;
				return _selectedAssets.OfType<Material>().Any();
			}
		}

		public Shader Shader
		{
			get
			{
				if (Asset != null && Asset.Shader.TryGetItem(out var shader))
					return shader;
				return null;
			}
		}

		public int ClampMode
		{
			set
			{
				TextureViewModel._clampMode = value;
				MessengerInstance.Send(_selectedTexture, OglPreviewViewModel.PreviewTextureEvent);
			}
			get => TextureViewModel._clampMode;
		}

		public int ChannelMode
		{
			set
			{
				TextureViewModel._channelMode = value;
				MessengerInstance.Send(_selectedTexture, OglPreviewViewModel.PreviewTextureEvent);
			}
			get => TextureViewModel._channelMode;
		}

		public bool IsExportable { set; get; } = false;

		public ICommand ExportCommand { private set; get; }

		public ICommand ExportSingleAssetCommand { private set; get; }

		public ICommand ExportSingleAssetWithDependenciesCommand { private set; get; }

		private SaveFileDialog _exportSaveFileDialog;

		public bool ShowEmptySlots
		{
			set
			{
				_showEmptySlots = value;
				RefreshTextures();
			}
			get => _showEmptySlots;
		}

		public ObservableCollection<TextureSlotItem> Textures { private set; get; }

		public int SelectedTextureIndex
		{
			set
			{
				_selectedTextureIndex = value;
				if (_selectedTextureIndex >= 0 && _selectedTextureIndex < Textures.Count)
				{
					SelectedTexture = Textures[_selectedTextureIndex]._item;
				}
				else
				{
					SelectedTexture = null;
				}
			}
			get => _selectedTextureIndex;
		}

		public MaterialViewModel()
		{
			Textures = new ObservableCollection<TextureSlotItem>();

			if (IsInDesignMode)
			{
			}
			else
			{
				_emptyTextureSlotItems = new TextureSlotItem[10];
				for (var i = 0; i < _emptyTextureSlotItems.Length; i++)
				{
					_emptyTextureSlotItems[i] = new TextureSlotItem(i, null);
				}

				_saveFilesDialog = new VistaFolderBrowserDialog();
				_saveFilesDialog.Description = Resources.Material_Dialog_SelectExportDir;
				_saveFilesDialog.UseDescriptionForTitle = true;
				_saveFilesDialog.ShowNewFolderButton = true;

				MessengerInstance.Register<AssetItem>(this, AssetTreeViewModel.AssetSelectedEvent, OnSelectAsset);
				MessengerInstance.Register<IReadOnlyList<AssetItem>>(this, AssetTreeViewModel.AssetsSelectedEvent,
					assets =>
					{
						_selectedAssets = assets ?? new List<AssetItem>();
						RaisePropertyChanged(nameof(ShowExportButton));
					});
				MessengerInstance.Register<object>(this, MainViewModel.CleanupEvent, unused =>
					{
						_selectedTexture = null;
						Asset = null;
						Textures.Clear();
						RaisePropertyChanged("SelectedTexture");
						RaisePropertyChanged("Asset");
					});

				ExportCommand = new RelayCommand(OnExport);

				ExportSingleAssetCommand = new RelayCommand(ExportSingleAsset);

				ExportSingleAssetWithDependenciesCommand = new RelayCommand(ExportSingleAssetWithDependencies);

				_exportSaveFileDialog = new SaveFileDialog();
				_exportSaveFileDialog.CreatePrompt = false;
				_exportSaveFileDialog.OverwritePrompt = true;
				_exportSaveFileDialog.AddExtension = true;
				_exportSaveFileDialog.Filter = "TPAC (*.tpac)|*.tpac";
				_exportSaveFileDialog.FilterIndex = 1;
				_exportSaveFileDialog.Title = Resources.SaveFileDialog_SelectSaveFile;
			}
		}

		private void OnSelectAsset(AssetItem assetItem)
		{
			var material = assetItem as Material;
			if (material != null)
			{
				Asset = material;
				IsExportable = false;
				//SelectedTexture = null;
				RefreshTextures();
				RaisePropertyChanged("Asset");
				RaisePropertyChanged("IsExportable");
				RaisePropertyChanged("Shader");
			}
		}

		private void RefreshTextures()
		{
			Textures.Clear();

			int i;
			if (ShowEmptySlots)
			{
				for (i = 0; i < _emptyTextureSlotItems.Length; i++)
				{
					Textures.Add(_emptyTextureSlotItems[i]);
				}
			}

			if (Asset != null)
			{
				foreach (var pair in Asset.Textures)
				{
					if (!pair.Value.IsEmpty() && pair.Value.TryGetItem(out var tex))
					{
						var item = new TextureSlotItem(pair.Key, tex);
						if (Textures.Count > pair.Key)
							Textures[pair.Key] = item;
						else
							Textures.Add(item);
					}
				}
			}

			i = 0;
			foreach (var pair in Asset.Textures)
			{
				if (!pair.Value.IsEmpty() && pair.Value.TryGetItem(out var tex) && tex.HasPixelData)
				{
					IsExportable = true;
					if (ShowEmptySlots)
						SelectedTextureIndex = pair.Key;
					else
						SelectedTextureIndex = i;
					break;
				}
				i++;
			}

			RaisePropertyChanged("SelectedTexture");
			RaisePropertyChanged("SelectedTextureIndex");
		}

		private void OnExport()
		{
			if (Asset == null || !IsExportable)
				return;
			if (_saveFilesDialog.ShowDialog().GetValueOrDefault(false))
			{
				var path = _saveFilesDialog.SelectedPath;
				MaterialExporter.MaterialExportOption option = 0;
				switch (PreferredFormat)
				{
					case 1:
						option |= MaterialExporter.MaterialExportOption.PreferPng;
						break;
					case 2:
						option |= MaterialExporter.MaterialExportOption.PreferDds;
						break;
				}
				MessengerInstance.Send(string.Format("Export {0} ...", Asset.Name), MainViewModel.StatusEvent);
				MaterialExporter.ExportToFolder(path, Asset, option);
				MessengerInstance.Send(string.Format("{0} exported", Asset.Name), MainViewModel.StatusEvent);
			}
		}

		private void ExportSingleAsset()
		{
			if (Asset == null)
				return;

			var mainVm = ServiceLocator.Current.GetInstance<MainViewModel>();
			var source = mainVm.AssetManager.LoadedPackages.Where(p => p.Items.Contains(Asset));
			if (source.Any())
			{
				var assetPackage = source.First();
				var suffix = AssetPackage.GetTypeSuffix(Asset.Type);
				_exportSaveFileDialog.FileName = Asset.Name + suffix;
				if (_exportSaveFileDialog.ShowDialog() == true)
				{
					var filePath = _exportSaveFileDialog.FileName;
					assetPackage.ExportSingleAsset(Asset, System.IO.Path.GetDirectoryName(filePath), System.IO.Path.GetFileNameWithoutExtension(filePath));
					MessengerInstance.Send<object>(null, AssetTreeViewModel.RefreshEvent);
				}
			}
		}

		private void ExportSingleAssetWithDependencies()
		{
			if (Asset == null)
				return;

			var roots = _selectedAssets.OfType<Material>().Cast<AssetItem>().ToList();
			if (roots.Count == 0)
				roots.Add(Asset);

			_exportSaveFileDialog.FileName = roots.Count == 1
				? roots[0].Name + AssetPackage.GetTypeSuffix(roots[0].Type)
				: "selected_materials_with_dependencies.tpac";
			if (_exportSaveFileDialog.ShowDialog() != true)
				return;

			var directory = System.IO.Path.GetDirectoryName(_exportSaveFileDialog.FileName);
			if (string.IsNullOrEmpty(directory))
				return;

			var assetsToExport = new List<AssetItem>();
			var exportedGuids = new HashSet<Guid>();
			var pending = new Queue<AssetItem>(roots);
			while (pending.Count > 0)
			{
				var assetItem = pending.Dequeue();
				AddUniqueAsset(assetItem, assetsToExport, exportedGuids);
				var material = assetItem as Material;
				if (material == null)
					continue;

				foreach (var textureDep in material.Textures.Values)
					if (textureDep.TryGetItem(out var texture) && !exportedGuids.Contains(texture.Guid))
						pending.Enqueue(texture);
			}

			var outputPath = _exportSaveFileDialog.FileName;
			if (!outputPath.EndsWith(".tpac", StringComparison.OrdinalIgnoreCase))
				outputPath += ".tpac";
			var exportPackage = new AssetPackage(Guid.NewGuid());
			exportPackage.Items.AddRange(assetsToExport);
			exportPackage.Save(outputPath);

			MessengerInstance.Send<object>(null, AssetTreeViewModel.RefreshEvent);
		}

		private static void AddUniqueAsset(AssetItem assetItem, ICollection<AssetItem> assets, ISet<Guid> exportedGuids)
		{
			if (assetItem == null)
				return;

			if (exportedGuids.Add(assetItem.Guid))
			{
				assets.Add(assetItem);
			}
		}

		public class TextureSlotItem
		{
			public int Slot { set; get; }
			public string Texture { set; get; }
			internal Texture _item;

			public TextureSlotItem(int slot, Texture item)
			{
				Slot = slot;
				_item = item;
				Texture = String.Empty;
				if (_item != null)
				{
					Texture = _item.Name;
					if (!_item.HasPixelData)
						Texture = Texture + " (TileSets)";
				}
			}
		}
	}
}
