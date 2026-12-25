using System.Windows;
using System.Windows.Controls;
using System.Windows.Navigation;

namespace Editor
{
    public partial class FirstTimeSetupPage : Page
    {
        BaseStartupFactory startupFactory;

        public FirstTimeSetupPage(BaseStartupFactory startupFactory)
        {
            InitializeComponent();
            this.startupFactory = startupFactory;
            if (Config.isConfigFolderChosen)
            {
                saveInDocumentsCheckBox.IsChecked = false;
                saveInDocumentsCheckBox.Visibility = Visibility.Collapsed;
            }
        }

        void ApplyConfigFolderChoice()
        {
            bool saveInDocuments = saveInDocumentsCheckBox.IsChecked == true;
            Config.createDocumentsFolderOnSave = saveInDocuments;
            Config.saveInAppFolder = !saveInDocuments && saveInDocumentsCheckBox.Visibility == Visibility.Visible;
        }

        private void CreateNewWorkspace_Click(object sender, RoutedEventArgs e)
        {
            ApplyConfigFolderChoice();
            NavigationService.Navigate(new CreateNewWorkspacePage(startupFactory, false));
        }

        private void OpenExistingWorkspace_Click(object sender, RoutedEventArgs e)
        {
            ApplyConfigFolderChoice();
            NavigationService.Navigate(new OpenExistingWorkspacePage(startupFactory, false));
        }

        private void Exit_Click(object sender, RoutedEventArgs e) => Application.Current.Shutdown();
    }
}
