using Editor;
using Shared;
using System.Windows;

namespace MapEditor;

public partial class SectionPropertiesDialog : Window
{
    public string musicKey => musicKeyTextBox.Text.Trim();
    public bool isGamblingGame => gamblingGameCheckBox.IsChecked == true;
    public bool isHighStakesGamblingGame => highStakesGamblingGameCheckBox.IsChecked == true;
    public bool hearsMasterSwordPullMusic => hearsMasterSwordPullCheckBox.IsChecked == true;
    public bool allowsFlute => allowsFluteCheckBox.IsChecked == true;
    public bool blackPastEdges => blackPastEdgesCheckBox.IsChecked == true;
    // Only meaningful for non-main sections, the only ones the field shows for
    public GridCoords? mainSectionChildPos { get; private set; }

    readonly bool isMain;

    public SectionPropertiesDialog(MapSection mapSection)
    {
        InitializeComponent();
        Title = $"Section Properties: {mapSection.name}";
        musicKeyTextBox.Text = mapSection.defaultMusicName;
        gamblingGameCheckBox.IsChecked = mapSection.isGamblingGame;
        highStakesGamblingGameCheckBox.IsChecked = mapSection.isHighStakesGamblingGame;
        hearsMasterSwordPullCheckBox.IsChecked = mapSection.hearsMasterSwordPullMusic;
        allowsFluteCheckBox.IsChecked = mapSection.allowsFlute;
        blackPastEdgesCheckBox.IsChecked = mapSection.blackPastEdges;

        isMain = mapSection.name == "main";
        childPosPanel.Visibility = isMain ? Visibility.Collapsed : Visibility.Visible;
        if (mapSection.mainSectionChildPos is GridCoords childPos)
        {
            childPosITextBox.Text = childPos.i.ToString();
            childPosJTextBox.Text = childPos.j.ToString();
        }
    }

    // A section runs at most one gambling game
    void OnGamblingGameChecked(object sender, RoutedEventArgs e)
    {
        highStakesGamblingGameCheckBox.IsChecked = false;
    }

    void OnHighStakesGamblingGameChecked(object sender, RoutedEventArgs e)
    {
        gamblingGameCheckBox.IsChecked = false;
    }

    void OnOkClick(object sender, RoutedEventArgs e)
    {
        if (!TryParseChildPos(out string error))
        {
            Prompt.ShowError(error);
            return;
        }
        DialogResult = true;
    }

    bool TryParseChildPos(out string error)
    {
        error = "";
        mainSectionChildPos = null;
        if (isMain) return true;

        string iText = childPosITextBox.Text.Trim();
        string jText = childPosJTextBox.Text.Trim();
        if (iText == "" && jText == "") return true;
        if (!int.TryParse(iText, out int i) || !int.TryParse(jText, out int j) || i < 0 || j < 0)
        {
            error = "Child position needs a non-negative row and col, or both left blank.";
            return false;
        }
        mainSectionChildPos = new GridCoords(i, j);
        return true;
    }
}
