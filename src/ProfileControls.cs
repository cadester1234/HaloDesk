using System;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using Microsoft.Win32;

namespace HaloDesk
{
    public sealed partial class Studio
    {
        readonly Grid widgetPane = new Grid();
        readonly Border profilePane = new Border { Visibility = Visibility.Collapsed, Background = CanvasColor };
        readonly ComboBox profileChoice = Choice("Active profile");
        readonly TextBox profileName = Field("Profile name", false);
        readonly StackPanel applicationList = new StackPanel();
        readonly TextBlock profileBadge = Text("Profiles", 13, MainText);
        readonly TextBlock profileError = Text("", 12, Paint("#FFC7A7"));
        readonly CheckBox automaticProfiles = Switch("Switch profiles with the active app");
        Button profilesButton, renameProfile, deleteProfile;
        StackPanel linkedApps;
        AppProfileManager profiles;
        bool loadingProfiles;

        void AddProfilesButton(DockPanel header)
        {
            profileBadge.MaxWidth = 120;
            profileBadge.TextTrimming = TextTrimming.CharacterEllipsis;
            profilesButton = ButtonBase(profileBadge, "Manage profiles", CardColor, LineColor, new Thickness(10, 3, 10, 3));
            profilesButton.Height = 32;
            profilesButton.Margin = new Thickness(0, 0, 8, 0);
            profilesButton.Visibility = Visibility.Collapsed;
            profilesButton.Click += delegate { ShowProfilePane(profilePane.Visibility != Visibility.Visible); };
            DockPanel.SetDock(profilesButton, Dock.Right);
            header.Children.Add(profilesButton);
        }

        internal void AttachProfiles(AppProfileManager manager)
        {
            profiles = manager;
            profilesButton.Visibility = Visibility.Visible;
            profilePane.Child = BuildProfilePane();
            RefreshProfileBadge();
        }

        void RefreshProfileBadge()
        {
            if (profiles == null) return;
            bool open = profilePane.Visibility == Visibility.Visible;
            string active = profiles.Active == null ? "Desktop" : profiles.Active.Name;
            profileBadge.Text = open ? "Widgets" : profiles.Active == null ? "Profiles" : active;
            profilesButton.ToolTip = open ? "Edit widgets in “" + active + "”" : "Manage profiles · " + active;
            AutomationProperties.SetName(profilesButton, open ? "Edit widgets" : "Manage profiles");
        }

        static Button ProfileButton(string label, string action, bool primary = false)
        {
            var button = ButtonBase(Text(label, 13, primary ? Mint : MainText), action,
                primary ? DarkMint : CardColor, LineColor, new Thickness(10, 3, 10, 3));
            button.MinHeight = 30;
            return button;
        }

        FrameworkElement BuildProfilePane()
        {
            var panel = new StackPanel { MaxWidth = 520, Margin = new Thickness(24, 19, 24, 18) };
            panel.Children.Add(Text("Profiles", 24, MainText, FontWeights.SemiBold));
            panel.Children.Add(SwitchRow("Switch with active app", automaticProfiles));
            automaticProfiles.Click += delegate
            {
                profiles.Automatic = automaticProfiles.IsChecked == true;
                changed("profiles");
            };
            panel.Children.Add(Rule());
            panel.Children.Add(NamedField("Active profile", profileChoice));
            profileChoice.SelectionChanged += delegate
            {
                if (loadingProfiles || profileChoice.SelectedIndex < 0) return;
                if (profiles.Activate(profileChoice.SelectedItem as AppProfile))
                {
                    LoadProfileDetails();
                    ProfileChanged(true);
                }
            };

            profileName.MaxLength = 60;
            var nameField = NamedField("Profile name", profileName);
            nameField.Margin = new Thickness(0, 12, 0, 0);
            panel.Children.Add(nameField);
            var actions = new WrapPanel { Margin = new Thickness(0, 8, 0, 0) };
            Button create = ProfileButton("Save as new", "Save current layout as a new profile", true);
            create.Click += delegate { ChangeProfileName(true); };
            actions.Children.Add(create);
            renameProfile = ProfileButton("Rename", "Rename active profile");
            renameProfile.Margin = new Thickness(6, 0, 0, 0);
            renameProfile.Click += delegate { ChangeProfileName(false); };
            actions.Children.Add(renameProfile);
            deleteProfile = ProfileButton("Delete", "Delete active profile");
            deleteProfile.Margin = new Thickness(6, 0, 0, 0);
            deleteProfile.Click += delegate
            {
                AppProfile active = profiles.Active;
                if (active == null || MessageBox.Show(this, "Delete “" + active.Name + "” and its application links?", "Delete profile",
                    MessageBoxButton.YesNo, MessageBoxImage.Question, MessageBoxResult.No) != MessageBoxResult.Yes) return;
                bool switched = profiles.Delete(active);
                ReloadProfileChoices();
                ProfileChanged(switched);
            };
            actions.Children.Add(deleteProfile);
            panel.Children.Add(actions);
            profileError.TextWrapping = TextWrapping.Wrap;
            profileError.Margin = new Thickness(0, 6, 0, 0);
            panel.Children.Add(profileError);

            linkedApps = new StackPanel();
            linkedApps.Children.Add(Rule());
            var appHeading = new DockPanel();
            Button browse = ProfileButton("Link app…", "Link an executable to this profile");
            browse.Click += delegate { BrowseApplication(); };
            DockPanel.SetDock(browse, Dock.Right);
            appHeading.Children.Add(browse);
            appHeading.Children.Add(Text("Linked applications", 14, MainText, FontWeights.SemiBold));
            linkedApps.Children.Add(appHeading);
            linkedApps.Children.Add(applicationList);
            panel.Children.Add(linkedApps);
            return new ScrollViewer { Content = panel, VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
                HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled };
        }

        void ShowProfilePane(bool open)
        {
            widgetPane.Visibility = open ? Visibility.Collapsed : Visibility.Visible;
            profilePane.Visibility = open ? Visibility.Visible : Visibility.Collapsed;
            if (open) ReloadProfileChoices();
            else Sync(true);
            RefreshProfileBadge();
        }

        void ReloadProfileChoices()
        {
            loadingProfiles = true;
            try
            {
                profileChoice.Items.Clear();
                profileChoice.Items.Add("Desktop");
                foreach (var profile in profiles.Saved.OrderBy(p => p.Name, StringComparer.CurrentCultureIgnoreCase))
                    profileChoice.Items.Add(profile);
                profileChoice.SelectedItem = (object)profiles.Active ?? "Desktop";
                automaticProfiles.IsChecked = profiles.Automatic;
                LoadProfileDetails();
            }
            finally { loadingProfiles = false; }
        }

        void LoadProfileDetails()
        {
            AppProfile active = profiles.Active;
            profileName.Text = active == null ? "" : active.Name;
            renameProfile.Visibility = deleteProfile.Visibility = linkedApps.Visibility = active == null ? Visibility.Collapsed : Visibility.Visible;
            ProfileError("");
            applicationList.Children.Clear();
            if (active == null) return;
            if (active.Applications.Count == 0)
            {
                var empty = Text("No linked applications", 12, Muted);
                empty.Margin = new Thickness(0, 8, 0, 0);
                applicationList.Children.Add(empty);
            }
            foreach (string file in active.Applications)
            {
                string path = file;
                var row = new DockPanel { Margin = new Thickness(0, 8, 0, 0) };
                Button unlink = ProfileButton("Unlink", "Unlink " + path);
                unlink.Margin = new Thickness(8, 0, 0, 0);
                unlink.Click += delegate
                {
                    active.Applications.Remove(path);
                    LoadProfileDetails();
                    changed("profiles");
                };
                DockPanel.SetDock(unlink, Dock.Right);
                row.Children.Add(unlink);
                var title = new StackPanel();
                title.Children.Add(Text(Path.GetFileName(path), 13, MainText));
                var detail = Text(path, 11, Muted);
                detail.TextTrimming = TextTrimming.CharacterEllipsis;
                detail.ToolTip = path;
                title.Children.Add(detail);
                row.Children.Add(title);
                applicationList.Children.Add(row);
            }
        }

        void ProfileChanged(bool layout)
        {
            changed(layout ? "profile-layout" : "profiles");
            Sync(true);
            RefreshProfileBadge();
        }

        void ProfileError(string message)
        {
            profileError.Text = message;
            profileError.Visibility = message.Length == 0 ? Visibility.Collapsed : Visibility.Visible;
        }

        void ChangeProfileName(bool create)
        {
            try
            {
                if (create) profiles.Create(profileName.Text);
                else profiles.Rename(profiles.Active, profileName.Text);
                ReloadProfileChoices();
                ProfileChanged(false);
            }
            catch (ArgumentException e) { ProfileError(e.Message); }
        }

        void BrowseApplication()
        {
            AppProfile target = profiles.Active;
            var dialog = new OpenFileDialog { Title = "Link an application", Filter = "Windows applications (*.exe)|*.exe", CheckFileExists = true };
            if (dialog.ShowDialog(this) != true || !profilePane.IsVisible || profiles.Active != target) return;
            try
            {
                profiles.Bind(target, dialog.FileName);
                LoadProfileDetails();
                changed("profiles");
            }
            catch (ArgumentException e) { ProfileError(e.Message); }
        }
    }
}
