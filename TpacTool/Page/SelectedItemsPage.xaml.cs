using System.Windows;
using System.Windows.Controls;
using CommonServiceLocator;

namespace TpacTool
{
	public partial class SelectedItemsPage : Page
	{
		public SelectedItemsPage()
		{
			InitializeComponent();
			DataContext = ServiceLocator.Current.GetInstance<MainViewModel>().SelectedItemsPanel;
		}

		private void RemoveSelectedItems_Click(object sender, RoutedEventArgs e)
		{
			(DataContext as SelectedItemsViewModel)?.RemoveSelectedItemsForView(SelectedItemsList);
		}
	}
}
