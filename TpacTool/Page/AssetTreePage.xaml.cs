using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Navigation;
using System.Windows.Shapes;

namespace TpacTool
{
    /// <summary>
    /// AssetTreePage.xaml 的交互逻辑
    /// </summary>
    public partial class AssetTreePage : Page
    {
        private AssetViewModel.Item _selectionAnchor;

        public AssetTreePage()
        {
            InitializeComponent();
        }

		private void LiteTreeViewControl_SelectionChanged(object sender, SelectionChangedEventArgs e)
		{
			var vm = DataContext as AssetTreeViewModel;
			/*if (vm != null && e.AddedItems.Count > 0)
			{
				var obj = e.AddedItems[0] as LiteTreeViewItemViewModel;
				var asset = obj.InnerObject as AssetTreeViewModel.AssetTreeNode;
				if (asset != null)
				{
					vm.SelectAsset(asset.Asset);
				}
			}*/
		}

		private void AssetTree_PreviewMouseLeftButtonDown(object sender, MouseButtonEventArgs e)
		{
			var item = FindParent<TreeViewItem>(e.OriginalSource as DependencyObject);
			var node = item?.DataContext as AssetViewModel.Item;
			var vm = DataContext as AssetTreeViewModel;
			if (node == null || vm == null)
				return;

			var selected = vm.AssetNodes.OfType<AssetViewModel.Item>()
				.Where(candidate => candidate.IsSelected).ToList();
			var hasControl = (Keyboard.Modifiers & ModifierKeys.Control) == ModifierKeys.Control;
			var hasShift = (Keyboard.Modifiers & ModifierKeys.Shift) == ModifierKeys.Shift;

			if (hasShift)
			{
				var anchor = _selectionAnchor ?? node;
				var allItems = FlattenItems(vm.TreeItemSource).ToList();
				var anchorIndex = allItems.IndexOf(anchor);
				var nodeIndex = allItems.IndexOf(node);
				if (anchorIndex < 0 || nodeIndex < 0)
				{
					selected.Clear();
					selected.Add(node);
				}
				else
				{
					var first = Math.Min(anchorIndex, nodeIndex);
					var last = Math.Max(anchorIndex, nodeIndex);
					var range = allItems.Skip(first).Take(last - first + 1);
					if (!hasControl)
						selected.Clear();
					foreach (var rangeNode in range)
						if (!selected.Contains(rangeNode))
							selected.Add(rangeNode);
				}
			}
			else if (hasControl)
			{
				if (selected.Contains(node))
					selected.Remove(node);
				else
					selected.Add(node);
			}
			else
			{
				selected.Clear();
				selected.Add(node);
			}

			vm.UpdateSelection(selected, node);
			if (!hasShift)
				_selectionAnchor = node;
			e.Handled = true;
		}

		private void AssetTree_SelectedItemChanged(object sender, RoutedPropertyChangedEventArgs<object> e)
		{
			var node = e.NewValue as AssetViewModel.Item;
			var vm = DataContext as AssetTreeViewModel;
			if (node != null && vm != null && !node.IsSelected)
				vm.UpdateSelection(new[] { node }, node);
		}

		private void AssetTree_PreviewMouseRightButtonDown(object sender, MouseButtonEventArgs e)
		{
			var item = FindParent<TreeViewItem>(e.OriginalSource as DependencyObject);
			var node = item?.DataContext as AssetViewModel.Item;
			var vm = DataContext as AssetTreeViewModel;
			if (node == null || vm == null || node.IsSelected)
				return;

			vm.UpdateSelection(new[] { node }, node);
			_selectionAnchor = node;
		}

		private static T FindParent<T>(DependencyObject child) where T : DependencyObject
		{
			while (child != null)
			{
				var parent = child as T;
				if (parent != null)
					return parent;
				child = VisualTreeHelper.GetParent(child);
			}
			return null;
		}

		private static IEnumerable<AssetViewModel.Item> FlattenItems(IEnumerable<AssetViewModel> roots)
		{
			if (roots == null)
				yield break;

			foreach (var root in roots)
			{
				var item = root as AssetViewModel.Item;
				if (item != null)
				{
					yield return item;
					continue;
				}

				foreach (var child in FlattenItems(root.Children))
					yield return child;
			}
		}
	}
}
