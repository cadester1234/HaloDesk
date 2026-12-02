using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Shapes;
using Forms = System.Windows.Forms;

namespace HaloDesk
{
    public sealed partial class Studio : Window
    {
        static readonly Brush CanvasColor = Paint("#151A1B");
        static readonly Brush SidebarColor = Paint("#111617");
        static readonly Brush CardColor = Paint("#1E2526");
        static readonly Brush LineColor = Paint("#34403F");
        static readonly Brush MainText = Paint("#EDF3EF");
        static readonly Brush Muted = Paint("#ACBBB5");
        static readonly Brush Mint = Paint("#9CE7C4");
        static readonly Brush DarkMint = Paint("#20392F");
        static readonly Brush Clear = Brushes.Transparent;
        static readonly FontFamily Sans = new FontFamily("Segoe UI");
        static readonly FontFamily Mono = new FontFamily("Consolas");
        const string TemplateStart = " xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation' xmlns:x='http://schemas.microsoft.com/winfx/2006/xaml' ";

        static readonly ControlTemplate ButtonFace = MakeTemplate("Button", @"
            <Border x:Name='face' Background='{TemplateBinding Background}' BorderBrush='{TemplateBinding BorderBrush}'
                BorderThickness='{TemplateBinding BorderThickness}' CornerRadius='6' Padding='{TemplateBinding Padding}'>
                <ContentPresenter HorizontalAlignment='{TemplateBinding HorizontalContentAlignment}' VerticalAlignment='Center'/>
            </Border><ControlTemplate.Triggers>
                <Trigger Property='IsMouseOver' Value='True'><Setter TargetName='face' Property='Opacity' Value='0.83'/></Trigger>
                <Trigger Property='IsPressed' Value='True'><Setter TargetName='face' Property='Opacity' Value='0.65'/></Trigger>
                <Trigger Property='IsKeyboardFocused' Value='True'><Setter TargetName='face' Property='BorderBrush' Value='#9CE7C4'/><Setter TargetName='face' Property='BorderThickness' Value='1'/></Trigger>
            </ControlTemplate.Triggers>");

        static readonly ControlTemplate SwitchFace = MakeTemplate("CheckBox", @"
            <Grid Background='Transparent'>
                <Border x:Name='track' Width='27' Height='16' CornerRadius='8' BorderBrush='#65726D' BorderThickness='1' Background='#252D2D' />
                <Grid Width='27' Height='16'>
                    <Ellipse x:Name='knob' Width='10' Height='10' Margin='3,0' HorizontalAlignment='Left' Fill='#AEBBB4'/>
                </Grid>
            </Grid><ControlTemplate.Triggers>
                <Trigger Property='IsChecked' Value='True'>
                    <Setter TargetName='track' Property='Background' Value='#9CE7C4'/><Setter TargetName='track' Property='BorderBrush' Value='#9CE7C4'/>
                    <Setter TargetName='knob' Property='Fill' Value='#15362A'/><Setter TargetName='knob' Property='HorizontalAlignment' Value='Right'/>
                </Trigger>
                <Trigger Property='IsKeyboardFocused' Value='True'><Setter TargetName='track' Property='BorderBrush' Value='White'/><Setter TargetName='track' Property='BorderThickness' Value='2'/></Trigger>
            </ControlTemplate.Triggers>");

        static readonly ControlTemplate SliderFace = MakeTemplate("Slider", @"
            <Grid Height='26' Background='Transparent'>
                <Border Margin='5,0' Height='4' CornerRadius='2' Background='#394643' VerticalAlignment='Center'/>
                <Track x:Name='PART_Track'>
                    <Track.DecreaseRepeatButton><RepeatButton Command='Slider.DecreaseLarge' Focusable='False'>
                        <RepeatButton.Template><ControlTemplate TargetType='RepeatButton'><Border Background='Transparent'>
                            <Border Height='4' Background='#9CE7C4' CornerRadius='2' VerticalAlignment='Center'/>
                        </Border></ControlTemplate></RepeatButton.Template>
                    </RepeatButton></Track.DecreaseRepeatButton>
                    <Track.Thumb><Thumb Width='14' Height='22' Focusable='False'>
                        <Thumb.Template><ControlTemplate TargetType='Thumb'><Grid Background='Transparent'>
                            <Ellipse Width='13' Height='13' Fill='#C0F2D9' VerticalAlignment='Center'/>
                        </Grid></ControlTemplate></Thumb.Template>
                    </Thumb></Track.Thumb>
                    <Track.IncreaseRepeatButton><RepeatButton Command='Slider.IncreaseLarge' Focusable='False'>
                        <RepeatButton.Template><ControlTemplate TargetType='RepeatButton'><Border Background='Transparent'/></ControlTemplate></RepeatButton.Template>
                    </RepeatButton></Track.IncreaseRepeatButton>
                </Track>
                <Border x:Name='focus' BorderBrush='Transparent' BorderThickness='1' CornerRadius='4' IsHitTestVisible='False'/>
            </Grid><ControlTemplate.Triggers>
                <Trigger Property='IsKeyboardFocused' Value='True'><Setter TargetName='focus' Property='BorderBrush' Value='#9CE7C4'/></Trigger>
            </ControlTemplate.Triggers>");

        static readonly ControlTemplate TextFace = MakeTemplate("TextBox", @"
            <Border x:Name='field' Background='{TemplateBinding Background}' BorderBrush='{TemplateBinding BorderBrush}'
                BorderThickness='1' CornerRadius='5'>
                <ScrollViewer x:Name='PART_ContentHost' VerticalAlignment='{TemplateBinding VerticalContentAlignment}' />
            </Border><ControlTemplate.Triggers>
                <Trigger Property='IsKeyboardFocused' Value='True'><Setter TargetName='field' Property='BorderBrush' Value='#9CE7C4'/></Trigger>
            </ControlTemplate.Triggers>");

        static readonly ControlTemplate ScrollFace = MakeTemplate("ScrollBar", @"
            <Grid Width='8' Background='Transparent'>
                <Track x:Name='PART_Track' IsDirectionReversed='True'>
                    <Track.DecreaseRepeatButton><RepeatButton Focusable='False' Command='{x:Static ScrollBar.PageUpCommand}'><RepeatButton.Template>
                        <ControlTemplate TargetType='RepeatButton'><Border Background='Transparent'/></ControlTemplate>
                    </RepeatButton.Template></RepeatButton></Track.DecreaseRepeatButton>
                    <Track.Thumb><Thumb MinHeight='18'><Thumb.Template><ControlTemplate TargetType='Thumb'>
                        <Border Margin='2,1' Background='#52615C' CornerRadius='2'/>
                    </ControlTemplate></Thumb.Template></Thumb></Track.Thumb>
                    <Track.IncreaseRepeatButton><RepeatButton Focusable='False' Command='{x:Static ScrollBar.PageDownCommand}'><RepeatButton.Template>
                        <ControlTemplate TargetType='RepeatButton'><Border Background='Transparent'/></ControlTemplate>
                    </RepeatButton.Template></RepeatButton></Track.IncreaseRepeatButton>
                </Track>
            </Grid>");

        static readonly ControlTemplate ChoiceFace = MakeTemplate("ComboBox", @"
            <Grid>
                <ToggleButton Focusable='False' ClickMode='Press' IsChecked='{Binding IsDropDownOpen, Mode=TwoWay, RelativeSource={RelativeSource TemplatedParent}}'>
                    <ToggleButton.Template><ControlTemplate TargetType='ToggleButton'>
                        <Border x:Name='box' Background='#111617' BorderBrush='#34403F' BorderThickness='1' CornerRadius='5'/>
                        <ControlTemplate.Triggers><Trigger Property='IsMouseOver' Value='True'><Setter TargetName='box' Property='BorderBrush' Value='#71867B'/></Trigger></ControlTemplate.Triggers>
                    </ControlTemplate></ToggleButton.Template>
                </ToggleButton>
                <Border x:Name='focus' BorderThickness='1' BorderBrush='Transparent' CornerRadius='5' IsHitTestVisible='False'/>
                <ContentPresenter Margin='10,0,25,0' VerticalAlignment='Center' IsHitTestVisible='False'
                    Content='{TemplateBinding SelectionBoxItem}' ContentTemplate='{TemplateBinding SelectionBoxItemTemplate}'
                    ContentTemplateSelector='{TemplateBinding ItemTemplateSelector}'/>
                <TextBlock x:Name='placeholder' Visibility='Collapsed' Text='Custom' Margin='10,0,25,0' VerticalAlignment='Center' Foreground='#ACBBB5' IsHitTestVisible='False'/>
                <Path HorizontalAlignment='Right' Margin='0,0,10,0' VerticalAlignment='Center' IsHitTestVisible='False' Stroke='#9CE7C4' StrokeThickness='1.5' Data='M0,0 L4,4 L8,0'/>
                <Popup x:Name='PART_Popup' Placement='Bottom' AllowsTransparency='True' Focusable='False'
                    IsOpen='{Binding IsDropDownOpen, RelativeSource={RelativeSource TemplatedParent}}'>
                    <Border MinWidth='{Binding ActualWidth, RelativeSource={RelativeSource TemplatedParent}}' MaxHeight='250'
                        Background='#1E2526' BorderBrush='#46554F' BorderThickness='1' CornerRadius='5' Padding='3'>
                        <ScrollViewer VerticalScrollBarVisibility='Auto' HorizontalScrollBarVisibility='Disabled' CanContentScroll='True'>
                            <ItemsPresenter KeyboardNavigation.DirectionalNavigation='Contained'/>
                        </ScrollViewer>
                    </Border>
                </Popup>
            </Grid>
            <ControlTemplate.Triggers>
                <Trigger Property='SelectedIndex' Value='-1'><Setter TargetName='placeholder' Property='Visibility' Value='Visible'/></Trigger>
                <Trigger Property='IsKeyboardFocusWithin' Value='True'><Setter TargetName='focus' Property='BorderBrush' Value='#9CE7C4'/></Trigger>
            </ControlTemplate.Triggers>");

        static readonly ControlTemplate ChoiceItemFace = MakeTemplate("ComboBoxItem", @"
            <Border x:Name='face' Padding='8,5' CornerRadius='3' Background='Transparent'>
                <ContentPresenter VerticalAlignment='Center'/>
            </Border>
            <ControlTemplate.Triggers>
                <Trigger Property='IsSelected' Value='True'><Setter TargetName='face' Property='Background' Value='#20392F'/></Trigger>
                <Trigger Property='IsHighlighted' Value='True'><Setter TargetName='face' Property='Background' Value='#34403F'/></Trigger>
            </ControlTemplate.Triggers>");

        sealed class WidgetRow
        {
            public Border Surface;
            public TextBlock Name;
            public CheckBox Toggle;
        }

        sealed class ColorField
        {
            public TextBox Input;
            public Button Picker;
            public readonly Dictionary<string, Button> Swatches = new Dictionary<string, Button>(StringComparer.OrdinalIgnoreCase);
        }

        sealed class DialogOwner : Forms.IWin32Window
        {
            public IntPtr Handle { get; private set; }
            public DialogOwner(Window window) { Handle = new WindowInteropHelper(window).Handle; }
        }

        readonly OverlaySettings settings;
        readonly Action<string> changed;
        readonly Action toggleVisibility;
        readonly Action done;
        readonly Dictionary<string, WidgetRow> rows = new Dictionary<string, WidgetRow>();
        readonly TextBlock count = Text("", 12, Muted);
        readonly TextBlock widgetHeading = Text("", 27, MainText, FontWeights.SemiBold);
        readonly TextBlock opacityReadout = Text("", 13, Mint);
        readonly TextBlock feedback = Text("", 12, Paint("#FFC7A7"));
        readonly Border widgetIcon = new Border();
        readonly TextBox widthInput = Field("Widget width", true);
        readonly TextBox heightInput = Field("Widget height", true);
        readonly TextBox locationInput = Field("Weather location", false);
        readonly StackPanel weatherPanel = new StackPanel();
        readonly StackPanel clockPanel = new StackPanel();
        readonly StackPanel notePanel = new StackPanel();
        readonly DockPanel sensorPanel = new DockPanel { Margin = new Thickness(0, 12, 0, 0) };
        readonly TextBlock sensorLogName = Text("", 12, Muted);
        Button resetSensorLog, directSensorSetup;
        bool installingSensor;
        readonly ComboBox styleChoice = Choice("Widget style");
        readonly ComboBox fontChoice = Choice("Widget font");
        readonly TextBlock favoriteStar = Text("☆", 19, Mint);
        Button favoriteButton;
        readonly ComboBox unitChoice = Choice("Weather temperature unit");
        readonly ComboBox networkUnitChoice = Choice("Network speed unit");
        readonly DockPanel networkPanel = new DockPanel { Margin = new Thickness(0, 12, 0, 0) };
        readonly TextBox styleName = Field("Style name", false);
        readonly TextBox noteInput = Field("Notepad text", false);
        readonly CheckBox noPanel = Switch("Transparent background");
        readonly CheckBox clockDate = Switch("Show date on clock");
        readonly TextBlock layoutHint = Text("", 12, Muted);
        readonly ScrollViewer inspectorScroll = new ScrollViewer();
        FrameworkElement panelColorRow;
        int[] customDialogColors;
        readonly Slider alpha = new Slider();
        readonly TextBlock visibilityText = Text("", 13, MainText, FontWeights.SemiBold);
        readonly Border visibilityIcon = new Border();
        readonly ColorField background = new ColorField();
        readonly ColorField foreground = new ColorField();
        WidgetSettings selected;
        bool refreshing;

        public Studio(OverlaySettings settings, Action<string> changed, Action toggleVisibility, Action done)
        {
            this.settings = settings;
            this.changed = changed;
            this.toggleVisibility = toggleVisibility;
            this.done = done;
            Title = "HaloDesk · Overlay studio";
            ShowInTaskbar = false;
            Topmost = true;
            ResizeMode = ResizeMode.NoResize;
            WindowStyle = WindowStyle.None;
            WindowStartupLocation = WindowStartupLocation.CenterScreen;
            Width = Math.Min(790, SystemParameters.WorkArea.Width);
            Height = Math.Min(706, SystemParameters.WorkArea.Height);
            Background = CanvasColor;
            Foreground = MainText;
            FontFamily = Sans;
            FontSize = 13;
            UseLayoutRounding = true;
            TextOptions.SetTextFormattingMode(this, TextFormattingMode.Display);
            Style scrollStyle = new Style(typeof(ScrollBar));
            scrollStyle.Setters.Add(new Setter(ScrollBar.TemplateProperty, ScrollFace));
            scrollStyle.Setters.Add(new Setter(ScrollBar.WidthProperty, 8.0));
            Resources.Add(typeof(ScrollBar), scrollStyle);
            selected = settings.Widgets.FirstOrDefault();

            Grid outer = new Grid();
            outer.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            outer.RowDefinitions.Add(new RowDefinition());
            outer.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            Put(outer, Header(), 0, 0);
            Grid body = widgetPane;
            body.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(Width < 680 ? 166 : 205) });
            body.ColumnDefinitions.Add(new ColumnDefinition());
            Put(body, Sidebar(), 0, 0);
            Put(body, Inspector(), 0, 1);
            Put(outer, body, 1, 0);
            Put(outer, profilePane, 1, 0);
            Put(outer, Footer(), 2, 0);
            Content = new Border { BorderThickness = new Thickness(1), BorderBrush = LineColor, Background = CanvasColor, Child = outer };
            PreviewKeyDown += delegate(object sender, KeyEventArgs e)
            {
                if (e.Key == Key.Escape && profilePane.IsVisible)
                {
                    if (profileChoice.IsDropDownOpen) return;
                    e.Handled = true;
                    ShowProfilePane(false);
                    return;
                }
                if (e.Key == Key.Escape && (styleChoice.IsDropDownOpen || fontChoice.IsDropDownOpen || unitChoice.IsDropDownOpen)) return;
                if (e.Key == Key.Escape || (e.Key == Key.System && e.SystemKey == Key.F4 && Keyboard.Modifiers == ModifierKeys.Alt))
                {
                    e.Handled = true;
                    Keyboard.ClearFocus();
                    this.done();
                }
            };
            IsVisibleChanged += delegate { if (!IsVisible && profilePane.Visibility == Visibility.Visible) ShowProfilePane(false); };
            Sync(true);
        }

        static Brush Paint(string value)
        {
            SolidColorBrush brush = new SolidColorBrush((Color)ColorConverter.ConvertFromString(value));
            brush.Freeze();
            return brush;
        }

        static ControlTemplate MakeTemplate(string target, string body)
        {
            return (ControlTemplate)XamlReader.Parse("<ControlTemplate " + TemplateStart + "TargetType='" + target + "'>" + body + "</ControlTemplate>");
        }

        static TextBlock Text(string value, double size, Brush color, FontWeight? weight = null)
        {
            return new TextBlock { Text = value, FontSize = size, Foreground = color, FontFamily = Sans,
                FontWeight = weight ?? FontWeights.Normal, VerticalAlignment = VerticalAlignment.Center };
        }

        static Button ButtonBase(object content, string name, Brush fill, Brush stroke, Thickness padding)
        {
            Button b = new Button { Content = content, Template = ButtonFace, Background = fill, BorderBrush = stroke,
                BorderThickness = new Thickness(1), Padding = padding, Cursor = Cursors.Hand, Foreground = MainText,
                HorizontalContentAlignment = HorizontalAlignment.Center, VerticalContentAlignment = VerticalAlignment.Center };
            AutomationProperties.SetName(b, name);
            return b;
        }

        static TextBox Field(string name, bool mono)
        {
            TextBox t = new TextBox { Template = TextFace, FontSize = 13, FontFamily = mono ? Mono : Sans,
                Height = 32, Foreground = MainText, CaretBrush = Mint, SelectionBrush = Paint("#477961"),
                Background = SidebarColor, BorderBrush = LineColor, Padding = new Thickness(9, 2, 7, 2),
                VerticalContentAlignment = VerticalAlignment.Center };
            AutomationProperties.SetName(t, name);
            return t;
        }

        static ComboBox Choice(string name)
        {
            Style item = new Style(typeof(ComboBoxItem));
            item.Setters.Add(new Setter(ComboBoxItem.TemplateProperty, ChoiceItemFace));
            item.Setters.Add(new Setter(ComboBoxItem.ForegroundProperty, MainText));
            ComboBox box = new ComboBox { Template = ChoiceFace, ItemContainerStyle = item, Foreground = MainText,
                FontFamily = Sans, FontSize = 13, Height = 32, IsTextSearchEnabled = true };
            AutomationProperties.SetName(box, name);
            return box;
        }

        static CheckBox Switch(string name)
        {
            CheckBox box = new CheckBox { Template = SwitchFace, Width = 35, Height = 30, Cursor = Cursors.Hand };
            AutomationProperties.SetName(box, name);
            return box;
        }

        static FrameworkElement SwitchRow(string title, CheckBox box)
        {
            DockPanel row = new DockPanel { Margin = new Thickness(0, 4, 0, 0) };
            DockPanel.SetDock(box, Dock.Right);
            row.Children.Add(box);
            Label label = new Label { Content = title, Target = box, Foreground = Muted, Padding = new Thickness(0), VerticalAlignment = VerticalAlignment.Center };
            row.Children.Add(label);
            return row;
        }

        static FrameworkElement NamedField(string name, Control control, Button action = null)
        {
            StackPanel column = new StackPanel();
            Label label = new Label { Content = name, Target = control, Foreground = Muted, FontSize = 12,
                Padding = new Thickness(0), Margin = new Thickness(0, 0, 0, 4) };
            column.Children.Add(label);
            if (action == null) column.Children.Add(control);
            else
            {
                DockPanel row = new DockPanel();
                DockPanel.SetDock(action, Dock.Right);
                action.Height = control.Height;
                action.Margin = new Thickness(5, 0, 0, 0);
                row.Children.Add(action);
                row.Children.Add(control);
                column.Children.Add(row);
            }
            return column;
        }

        static void Put(Grid grid, UIElement child, int row, int column)
        {
            Grid.SetRow(child, row);
            Grid.SetColumn(child, column);
            grid.Children.Add(child);
        }

        static StackPanel Inline()
        {
            return new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        }

        static Border Rule()
        {
            return new Border { Height = 1, Background = LineColor, Margin = new Thickness(0, 12, 0, 12) };
        }

        static FrameworkElement MakeIcon(string id, Brush ink, double size)
        {
            string data;
            switch (id)
            {
                case "brand": data = "M3,7 L11,3 L21,7 L13,11 Z M3,12 L13,16 L21,12 M3,17 L13,21 L21,17"; break;
                case "clock": data = "M12,2.7 A9.3,9.3 0 1 1 11.99,2.7 M12,6.5 V12 L16,14.5"; break;
                case "date": data = "M3.5,5.5 H20.5 V20 H3.5 Z M3.5,10 H20.5 M8,3 V7.5 M16,3 V7.5 M7.5,14 H10 M13.5,14 H16"; break;
                case "note": data = "M5,3.5 H18.5 V16 L14,20.5 H5 Z M14,20 V15.5 H18 M8,8 H15.5 M8,11.5 H14"; break;
                case "pick": data = "M15.8,3.5 A2.3,2.3 0 0 1 19.2,6.7 L16.5,9.5 L18,11 L16.5,12.5 L15.1,11.2 L8,18.3 L4,19.8 L5.5,15.7 L12.7,8.7 L11.3,7.3 L12.8,5.8 L14.3,7.2 Z"; break;
                case "weather": data = "M3,16 A4,4 0 0 1 6.8,12 A5.4,5.4 0 0 1 17.1,13 A3.5,3.5 0 1 1 18.2,19.8 H7 A4,4 0 0 1 3,16 M13,7 A3.8,3.8 0 0 1 20.4,9 M16.6,2 V3.1 M22.4,4.5 L21.6,5.3 M10.6,4.6 L11.4,5.3"; break;
                case "cpu": data = "M6,5.5 H18 V18.5 H6 Z M9,8.5 H15 V15.5 H9 Z M9,2.5 V5 M15,2.5 V5 M9,19 V21.5 M15,19 V21.5 M2.5,9 H5.5 M2.5,15 H5.5 M18.5,9 H21.5 M18.5,15 H21.5"; break;
                case "memory": data = "M2.7,6.5 H21.3 V16.8 H2.7 Z M6,10 V13 M10,10 V13 M14,10 V13 M18,10 V13 M5,17 V19.5 M9.5,17 V19.5 M14,17 V19.5 M18.5,17 V19.5"; break;
                case "temps": data = "M9,13.8 V5.3 A3,3 0 0 1 15,5.3 V13.8 A5,5 0 1 1 9,13.8 Z M12,8.4 V16.2 M12,16.2 A1.2,1.2 0 1 1 11.99,16.2 M17.8,6 H20 M17.8,9.6 H19.4"; break;
                case "display": data = "M3,4.7 H21 V16.7 H3 Z M12,17 V20 M8,20 H16"; break;
                case "network": data = "M6,3 V19 M2,15 L6,19 L10,15 M17,21 V5 M13,9 L17,5 L21,9"; break;
                case "gpu": data = "M2,5 H22 V17 H3 V20 M6,17 V20 H14 V17 M2,2 V17 M16,8 A3,3 0 1 1 15.99,8 M5,9 H9 M5,12 H9"; break;
                case "check": data = "M4.8,12.4 L9.7,17.2 L19.4,7.2"; break;
                case "eye-off": data = "M3.2,3.2 L20.8,20.8 M10,5.2 A12.5,12.5 0 0 1 21.8,12 A16.2,16.2 0 0 1 18.6,15.8 M15.3,18.2 C10.2,20.1 4.8,16.8 2.2,12 A17,17 0 0 1 6.4,7.5"; break;
                default: data = "M2.2,12 C7.2,2.8 16.8,2.8 21.8,12 C16.8,21.2 7.2,21.2 2.2,12 Z M12,8.9 A3.1,3.1 0 1 1 11.99,8.9"; break;
            }
            Canvas space = new Canvas { Width = 24, Height = 24 };
            space.Children.Add(new Path { Data = Geometry.Parse(data), Stroke = ink, StrokeThickness = id == "brand" ? 1.9 : 1.55,
                StrokeStartLineCap = PenLineCap.Round, StrokeEndLineCap = PenLineCap.Round, StrokeLineJoin = PenLineJoin.Round });
            return new Viewbox { Width = size, Height = size, Child = space, IsHitTestVisible = false };
        }

        FrameworkElement Header()
        {
            DockPanel content = new DockPanel();
            StackPanel accept = Inline();
            accept.Children.Add(MakeIcon("check", SidebarColor, 15));
            TextBlock doneText = Text("Done", 13, SidebarColor, FontWeights.SemiBold);
            doneText.Margin = new Thickness(6, 0, 0, 0);
            accept.Children.Add(doneText);
            Button finish = ButtonBase(accept, "Finish editing", Mint, Mint, new Thickness(12, 3, 12, 3));
            finish.Height = 32;
            finish.ToolTip = "Finish editing (Esc)";
            finish.Click += delegate { done(); };
            DockPanel.SetDock(finish, Dock.Right);
            content.Children.Add(finish);
            AddProfilesButton(content);
            WrapPanel name = new WrapPanel { VerticalAlignment = VerticalAlignment.Center };
            name.Children.Add(MakeIcon("brand", Mint, 25));
            TextBlock brand = Text("HaloDesk", 20, MainText, FontWeights.SemiBold);
            brand.Margin = new Thickness(9, 0, 15, 0);
            name.Children.Add(brand);
            name.Children.Add(new Border { Width = 1, Height = 16, Background = LineColor, VerticalAlignment = VerticalAlignment.Center });
            TextBlock page = Text("Overlay studio", 14, Muted);
            page.Margin = new Thickness(15, 1, 0, 0);
            name.Children.Add(page);
            content.Children.Add(name);
            Border bar = new Border { Child = content, Padding = new Thickness(20, 13, 16, 13), Background = SidebarColor,
                BorderThickness = new Thickness(0, 0, 0, 1), BorderBrush = LineColor };
            bar.MouseLeftButtonDown += delegate(object sender, MouseButtonEventArgs e)
            {
                if (!finish.IsMouseOver && !profilesButton.IsMouseOver && e.LeftButton == MouseButtonState.Pressed) DragMove();
            };
            return bar;
        }

        FrameworkElement Sidebar()
        {
            StackPanel items = new StackPanel { Margin = new Thickness(11, 21, 10, 12) };
            DockPanel label = new DockPanel { Margin = new Thickness(8, 0, 6, 10) };
            count.FontFamily = Mono;
            DockPanel.SetDock(count, Dock.Right);
            label.Children.Add(count);
            label.Children.Add(Text("Widgets", 14, MainText, FontWeights.SemiBold));
            items.Children.Add(label);
            foreach (WidgetSettings w in settings.Widgets)
            {
                WidgetSettings widget = w;
                WidgetRow item = new WidgetRow();
                Grid row = new Grid();
                row.ColumnDefinitions.Add(new ColumnDefinition());
                row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                StackPanel title = Inline();
                title.Children.Add(MakeIcon(w.Id, Muted, 17));
                item.Name = Text(w.Title, 13, MainText);
                item.Name.Margin = new Thickness(9, 0, 0, 0);
                title.Children.Add(item.Name);
                Button choose = ButtonBase(title, "Edit " + w.Title, Clear, Clear, new Thickness(4, 0, 0, 0));
                choose.HorizontalContentAlignment = HorizontalAlignment.Left;
                choose.ToolTip = "Customize " + w.Title;
                choose.Click += delegate { SelectWidget(widget.Id); };
                Put(row, choose, 0, 0);
                item.Toggle = new CheckBox { Template = SwitchFace, Width = 35, Height = 36, Cursor = Cursors.Hand };
                AutomationProperties.SetName(item.Toggle, "Enable " + w.Title);
                item.Toggle.Click += delegate
                {
                    widget.Enabled = item.Toggle.IsChecked == true;
                    changed(widget.Id);
                    RefreshState();
                };
                Put(row, item.Toggle, 0, 1);
                item.Surface = new Border { Child = row, Height = 42, CornerRadius = new CornerRadius(7), BorderThickness = new Thickness(1),
                    Margin = new Thickness(0, 1, 0, 1), Padding = new Thickness(3, 0, 1, 0) };
                rows.Add(w.Id, item);
                items.Children.Add(item.Surface);
            }
            ScrollViewer scroller = new ScrollViewer { Content = items, VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
                HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled };
            return new Border { Child = scroller, Background = SidebarColor, BorderBrush = LineColor, BorderThickness = new Thickness(0, 0, 1, 0) };
        }

        FrameworkElement Inspector()
        {
            StackPanel content = new StackPanel { Margin = new Thickness(Width < 680 ? 16 : 23, 17, Width < 680 ? 16 : 23, 16) };
            StackPanel header = Inline();
            widgetIcon.Background = DarkMint;
            widgetIcon.CornerRadius = new CornerRadius(9);
            widgetIcon.Width = 38;
            widgetIcon.Height = 38;
            header.Children.Add(widgetIcon);
            widgetHeading.Margin = new Thickness(11, 0, 0, 0);
            header.Children.Add(widgetHeading);
            content.Children.Add(header);
            WidgetContent(content);
            content.Children.Add(Rule());
            content.Children.Add(Text("Appearance", 14, MainText, FontWeights.SemiBold));
            Grid choices = new Grid { Margin = new Thickness(0, 8, 0, 4) };
            choices.ColumnDefinitions.Add(new ColumnDefinition());
            choices.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(12) });
            choices.ColumnDefinitions.Add(new ColumnDefinition());
            favoriteButton = ButtonBase(favoriteStar, "Favorite style", CardColor, LineColor, new Thickness(0));
            favoriteButton.Width = 32;
            favoriteButton.Click += delegate { ToggleFavorite(); };
            Put(choices, NamedField("Style", styleChoice, favoriteButton), 0, 0);
            Button importFont = ButtonBase(Text("Import", 12, Mint), "Import font", CardColor, LineColor, new Thickness(8, 2, 8, 2));
            importFont.ToolTip = "Import a TrueType or OpenType font";
            importFont.Click += delegate { ImportFont(); };
            Put(choices, NamedField("Font", fontChoice, importFont), 0, 2);
            content.Children.Add(choices);
            styleChoice.DisplayMemberPath = "DisplayName";
            TextSearch.SetTextPath(styleChoice, "Name");
            styleChoice.ItemsSource = WidgetStyles.Picker(settings);
            styleChoice.SelectionChanged += delegate
            {
                var preset = styleChoice.SelectedItem as WidgetPreset;
                if (refreshing || selected == null || preset == null) return;
                WidgetStyles.Apply(selected, preset);
                Sync(true);
                changed(selected.Id);
            };
            fontChoice.ItemsSource = FontLibrary.Current.Choices();
            fontChoice.SelectionChanged += delegate
            {
                string value = FontLibrary.KeyOf(fontChoice.SelectedItem);
                if (refreshing || selected == null || value == null) return;
                selected.FontName = value;
                SyncStyleSelection();
                changed(selected.Id);
            };
            content.Children.Add(SwitchRow("Transparent background", noPanel));
            noPanel.Click += delegate
            {
                if (selected == null) return;
                selected.TransparentBackground = noPanel.IsChecked == true;
                Sync(false);
                changed(selected.Id);
            };
            panelColorRow = ColorRow("Panel color", background, true, new[] { "#141B20", "#263A33", "#293644", "#3D2D3F" });
            content.Children.Add(panelColorRow);
            content.Children.Add(ColorRow("Text color", foreground, false, new[] { "#F2F5F3", "#9CE7C4", "#B7D4FF", "#EBC6DC" }));
            DockPanel opacityLabel = new DockPanel { Margin = new Thickness(0, 12, 0, 0) };
            opacityReadout.FontFamily = Mono;
            DockPanel.SetDock(opacityReadout, Dock.Right);
            opacityLabel.Children.Add(opacityReadout);
            opacityLabel.Children.Add(Text("Opacity", 13, Muted));
            content.Children.Add(opacityLabel);
            alpha.Template = SliderFace;
            alpha.Minimum = 0;
            alpha.Maximum = 100;
            alpha.SmallChange = 1;
            alpha.LargeChange = 10;
            alpha.TickFrequency = 1;
            alpha.IsSnapToTickEnabled = true;
            alpha.IsMoveToPointEnabled = true;
            alpha.Cursor = Cursors.Hand;
            AutomationProperties.SetName(alpha, "Widget opacity, percent");
            alpha.ValueChanged += delegate
            {
                if (refreshing || selected == null) return;
                selected.Opacity = alpha.Value / 100;
                opacityReadout.Text = Math.Round(alpha.Value) + "%";
                changed(selected.Id);
            };
            content.Children.Add(alpha);
            StyleLibrary(content);
            content.Children.Add(Rule());
            content.Children.Add(Text("Size & position", 14, MainText, FontWeights.SemiBold));
            Grid dims = new Grid { Margin = new Thickness(0, 9, 0, 0) };
            dims.ColumnDefinitions.Add(new ColumnDefinition());
            dims.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(14) });
            dims.ColumnDefinitions.Add(new ColumnDefinition());
            Put(dims, Dimension("Width", widthInput), 0, 0);
            Put(dims, Dimension("Height", heightInput), 0, 2);
            BindCommit(widthInput, delegate { CommitDimension(true); });
            BindCommit(heightInput, delegate { CommitDimension(false); });
            content.Children.Add(dims);
            layoutHint.TextWrapping = TextWrapping.Wrap;
            layoutHint.Margin = new Thickness(0, 9, 0, 0);
            content.Children.Add(layoutHint);
            inspectorScroll.Content = content;
            inspectorScroll.VerticalScrollBarVisibility = ScrollBarVisibility.Auto;
            inspectorScroll.HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled;
            return inspectorScroll;
        }

        void WidgetContent(StackPanel content)
        {
            clockPanel.Children.Add(SwitchRow("Show date on clock", clockDate));
            clockDate.Click += delegate
            {
                if (refreshing || selected == null || selected.Id != "clock") return;
                selected.ShowClockDate = clockDate.IsChecked == true;
                changed(selected.Id);
            };
            content.Children.Add(clockPanel);
            notePanel.Margin = new Thickness(0, 12, 0, 0);
            noteInput.AcceptsReturn = true;
            noteInput.TextWrapping = TextWrapping.Wrap;
            noteInput.Height = 96;
            noteInput.VerticalContentAlignment = VerticalAlignment.Stretch;
            noteInput.VerticalScrollBarVisibility = ScrollBarVisibility.Auto;
            noteInput.HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled;
            noteInput.Padding = new Thickness(8, 6, 8, 6);
            noteInput.MaxLength = OverlaySettings.MaxNoteLength;
            noteInput.TextChanged += delegate
            {
                if (refreshing || selected == null || selected.Id != "note" || noteInput.Text == settings.NoteText) return;
                settings.NoteText = noteInput.Text;
                changed("note-text");
            };
            notePanel.Children.Add(NamedField("Note text", noteInput));
            content.Children.Add(notePanel);
            WeatherLocation();
            content.Children.Add(weatherPanel);
            networkUnitChoice.DisplayMemberPath = "Value";
            networkUnitChoice.SelectedValuePath = "Key";
            networkUnitChoice.ItemsSource = NetworkUnits.Choices;
            networkUnitChoice.Width = 155;
            networkUnitChoice.SelectionChanged += delegate(object sender, SelectionChangedEventArgs e)
            {
                if (refreshing || selected == null || selected.Id != "network" || e.AddedItems.Count == 0) return;
                string unit = ((KeyValuePair<string, string>)e.AddedItems[0]).Key;
                if (unit == selected.NetworkUnit) return;
                selected.NetworkUnit = unit;
                changed(selected.Id);
            };
            DockPanel.SetDock(networkUnitChoice, Dock.Right);
            networkPanel.Children.Add(networkUnitChoice);
            networkPanel.Children.Add(new Label { Content = "Speed unit", Target = networkUnitChoice,
                Foreground = Muted, FontSize = 13, Padding = new Thickness(0), VerticalAlignment = VerticalAlignment.Center });
            content.Children.Add(networkPanel);
            directSensorSetup = ButtonBase(Text("Set up CPU sensor…", 12, Mint), "Set up direct CPU temperature monitoring", DarkMint, LineColor, new Thickness(9, 3, 9, 3));
            directSensorSetup.Margin = new Thickness(6, 0, 0, 0);
            directSensorSetup.Click += delegate { InstallSensor(); };
            DockPanel.SetDock(directSensorSetup, Dock.Right);
            sensorPanel.Children.Add(directSensorSetup);
            var choose = ButtonBase(Text("Choose log…", 12, MainText), "Choose iCUE sensor log", CardColor, LineColor, new Thickness(8, 3, 8, 3));
            choose.ToolTip = "Choose an optional iCUE sensor log";
            choose.Click += delegate {
                var dialog = new Microsoft.Win32.OpenFileDialog { Title = "Choose iCUE sensor log", Filter = "iCUE sensor log (*.csv)|*.csv", CheckFileExists = true };
                if (dialog.ShowDialog(this) == true) SetSensorLog(dialog.FileName);
            };
            DockPanel.SetDock(choose, Dock.Right);
            sensorPanel.Children.Add(choose);
            resetSensorLog = ButtonBase(Text("Auto", 12, MainText), "Restore automatic sensor log discovery", CardColor, LineColor, new Thickness(8, 3, 8, 3));
            resetSensorLog.Margin = new Thickness(0, 0, 6, 0);
            resetSensorLog.Click += delegate { SetSensorLog(null); };
            DockPanel.SetDock(resetSensorLog, Dock.Right);
            sensorPanel.Children.Add(resetSensorLog);
            sensorLogName.TextTrimming = TextTrimming.CharacterEllipsis;
            sensorLogName.VerticalAlignment = VerticalAlignment.Center;
            sensorPanel.Children.Add(sensorLogName);
            content.Children.Add(sensorPanel);
        }

        void SetSensorLog(string path)
        {
            settings.IcueSensorLog = path;
            Sync(true);
            changed("cpu-sensor-log");
        }

        async void InstallSensor()
        {
            if (installingSensor) return;
            if (MessageBox.Show(this, "Install the PawnIO hardware driver and the HaloDesk CPU Sensor service on this PC?",
                "Set up direct CPU monitoring", MessageBoxButton.OKCancel, MessageBoxImage.Question) != MessageBoxResult.OK) return;
            installingSensor = true;
            directSensorSetup.IsEnabled = false;
            try
            {
                await System.Threading.Tasks.Task.Run((Action)SensorSetup.Install);
                SetSensorLog(null);
                ShowFeedback("Direct CPU sensor installed.", true);
            }
            catch (System.ComponentModel.Win32Exception error)
            {
                ShowFeedback(error.NativeErrorCode == 1223 ? "Sensor setup canceled." : error.Message);
            }
            catch (Exception error) { ShowFeedback(error.Message); }
            finally { installingSensor = false; directSensorSetup.IsEnabled = true; }
        }

        void StyleLibrary(StackPanel content)
        {
            content.Children.Add(Rule());
            DockPanel actions = new DockPanel();
            Button applyAll = ButtonBase(Text("Apply style to all", 12, Mint, FontWeights.SemiBold), "Apply style to all widgets", DarkMint, LineColor, new Thickness(9, 3, 9, 3));
            applyAll.Height = 29;
            applyAll.ToolTip = "Copy the current style, font and colors to every widget";
            applyAll.Click += delegate
            {
                if (selected == null) return;
                WidgetStyles.ApplyToAll(settings, selected);
                changed("all-appearance");
                ShowFeedback("Applied this style to all widgets.", true);
            };
            DockPanel.SetDock(applyAll, Dock.Right);
            actions.Children.Add(applyAll);
            actions.Children.Add(Text("Style library", 14, MainText, FontWeights.SemiBold));
            content.Children.Add(actions);
            Grid save = new Grid { Margin = new Thickness(0, 7, 0, 0) };
            save.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            save.ColumnDefinitions.Add(new ColumnDefinition());
            save.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            Label nameLabel = new Label { Content = "Style name", Target = styleName, VerticalAlignment = VerticalAlignment.Center,
                Foreground = Muted, Padding = new Thickness(0), Margin = new Thickness(0, 0, 9, 0) };
            Put(save, nameLabel, 0, 0);
            styleName.MaxLength = WidgetStyles.MaxNameLength;
            Put(save, styleName, 0, 1);
            Button saveButton = ButtonBase(Text("Save favorite", 13, MainText), "Save style", CardColor, LineColor, new Thickness(10, 3, 10, 3));
            saveButton.ToolTip = "Save this style, font and colors as a favorite";
            saveButton.Height = 32;
            saveButton.Margin = new Thickness(6, 0, 0, 0);
            saveButton.Click += delegate { SaveStyle(); };
            styleName.KeyDown += delegate(object sender, KeyEventArgs e)
            {
                if (e.Key == Key.Enter) { e.Handled = true; SaveStyle(); }
            };
            Put(save, saveButton, 0, 2);
            content.Children.Add(save);
            feedback.TextWrapping = TextWrapping.Wrap;
            feedback.Margin = new Thickness(0, 5, 0, 0);
            feedback.Visibility = Visibility.Collapsed;
            content.Children.Add(feedback);
        }

        void SaveStyle()
        {
            if (selected == null) return;
            try
            {
                var saved = WidgetStyles.Save(settings, styleName.Text, selected);
                ReloadStyles(saved.Id);
                styleName.Clear();
                changed("styles");
                ShowFeedback("Saved “" + saved.Name + "” to favorites.", true);
            }
            catch (ArgumentException error) { ShowFeedback(error.Message); }
        }

        void ImportFont()
        {
            if (selected == null) return;
            var dialog = new Microsoft.Win32.OpenFileDialog {
                Title = "Import font", Filter = "Font files (*.ttf, *.otf)|*.ttf;*.otf", CheckFileExists = true
            };
            if (dialog.ShowDialog(this) != true) return;
            try
            {
                var font = FontLibrary.Current.Import(dialog.FileName);
                refreshing = true;
                try { fontChoice.ItemsSource = FontLibrary.Current.Choices(); }
                finally { refreshing = false; }
                fontChoice.SelectedItem = font;
                ShowFeedback("Imported " + font.Name + ".", true);
            }
            catch (Exception error)
            {
                if (!FontLibrary.IsFontError(error)) throw;
                ShowFeedback("Could not import this font. Choose a readable .ttf or .otf file.");
            }
        }

        void ToggleFavorite()
        {
            var preset = styleChoice.SelectedItem as WidgetPreset;
            if (preset == null)
            {
                styleName.Focus();
                styleName.BringIntoView();
                ShowFeedback("Enter a name to save this favorite.", true);
                return;
            }
            if (!settings.FavoriteStyleIds.Remove(preset.Id)) settings.FavoriteStyleIds.Add(preset.Id);
            ReloadStyles(preset.Id);
            changed("styles");
        }

        void ReloadStyles(string selectedId)
        {
            bool previous = refreshing;
            refreshing = true;
            try
            {
                var presets = WidgetStyles.Picker(settings);
                styleChoice.ItemsSource = presets;
                styleChoice.SelectedItem = presets.FirstOrDefault(p => p.Id == selectedId);
                SyncFavoriteButton();
            }
            finally { refreshing = previous; }
        }

        void SyncFavoriteButton()
        {
            var preset = styleChoice.SelectedItem as WidgetPreset;
            bool favorite = preset != null && settings.FavoriteStyleIds.Contains(preset.Id);
            favoriteStar.Text = favorite ? "★" : "☆";
            favoriteButton.ToolTip = favorite ? "Remove from favorites" : "Add to favorites";
            AutomationProperties.SetHelpText(favoriteButton, (string)favoriteButton.ToolTip);
        }

        void SyncFontSelection()
        {
            if (fontChoice.Items.OfType<ImportedFont>().Any(f => f.Family == null && f.Key != selected.FontName))
                fontChoice.ItemsSource = FontLibrary.Current.Choices();
            var option = fontChoice.Items.Cast<object>().FirstOrDefault(f => FontLibrary.KeyOf(f) == selected.FontName);
            if (option == null && FontLibrary.IsImportedKey(selected.FontName))
            {
                var missing = new ImportedFont { Key = selected.FontName, Label = "Missing imported font" };
                var choices = FontLibrary.Current.Choices();
                choices.Add(missing);
                fontChoice.ItemsSource = choices;
                option = missing;
            }
            fontChoice.SelectedItem = option;
        }

        FrameworkElement ColorRow(string name, ColorField field, bool panel, string[] values)
        {
            Grid row = new Grid { Margin = new Thickness(0, 9, 0, 0) };
            row.ColumnDefinitions.Add(new ColumnDefinition());
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            Put(row, Text(name, 13, Muted), 0, 0);
            StackPanel swatches = Inline();
            foreach (string value in values)
            {
                string hex = value;
                Button swatch = ButtonBase(null, name + " " + hex, Paint(hex), LineColor, new Thickness(0));
                swatch.Width = 22;
                swatch.Height = 22;
                swatch.ToolTip = hex;
                swatch.Margin = new Thickness(0, 0, 5, 0);
                swatch.Click += delegate
                {
                    field.Input.Text = hex;
                    CommitColor(field, panel);
                };
                field.Swatches.Add(hex, swatch);
                swatches.Children.Add(swatch);
            }
            Put(row, swatches, 0, 1);
            field.Input = Field(name + " hex value", true);
            field.Input.Width = 88;
            field.Input.MaxLength = 9;
            field.Input.ToolTip = "Enter a hex color, such as #9CE7C4";
            field.Input.Margin = new Thickness(5, 0, 0, 0);
            BindCommit(field.Input, delegate { CommitColor(field, panel); });
            Put(row, field.Input, 0, 2);
            field.Picker = ButtonBase(MakeIcon("pick", Mint, 16), panel ? "Choose panel color" : "Choose text color",
                CardColor, LineColor, new Thickness(0));
            field.Picker.Width = 32;
            field.Picker.Height = 32;
            field.Picker.Margin = new Thickness(5, 0, 0, 0);
            field.Picker.ToolTip = "Open color picker";
            field.Picker.Click += delegate { PickColor(field, panel); };
            Put(row, field.Picker, 0, 3);
            return row;
        }

        void PickColor(ColorField field, bool panel)
        {
            if (selected == null) return;
            using (var dialog = new Forms.ColorDialog())
            {
                dialog.FullOpen = true;
                dialog.AnyColor = true;
                dialog.Color = System.Drawing.ColorTranslator.FromHtml(panel ? selected.Background : selected.Foreground);
                if (customDialogColors != null) dialog.CustomColors = customDialogColors;
                if (dialog.ShowDialog(new DialogOwner(this)) != Forms.DialogResult.OK) return;
                customDialogColors = dialog.CustomColors;
                field.Input.Text = String.Format(CultureInfo.InvariantCulture, "#{0:X2}{1:X2}{2:X2}", dialog.Color.R, dialog.Color.G, dialog.Color.B);
                CommitColor(field, panel);
            }
        }

        static FrameworkElement Dimension(string name, TextBox field)
        {
            DockPanel group = new DockPanel();
            TextBlock label = Text(name, 13, Muted);
            label.Margin = new Thickness(0, 0, 8, 0);
            DockPanel.SetDock(label, Dock.Left);
            group.Children.Add(label);
            field.MaxLength = 8;
            group.Children.Add(field);
            return group;
        }

        void WeatherLocation()
        {
            weatherPanel.Margin = new Thickness(0, 12, 0, 0);
            weatherPanel.Children.Add(Text("Weather location", 13, Muted));
            DockPanel entry = new DockPanel { Margin = new Thickness(0, 9, 0, 0) };
            Button apply = ButtonBase(Text("Apply", 13, MainText), "Apply weather location", CardColor, LineColor, new Thickness(10, 3, 10, 3));
            apply.Height = 32;
            apply.Margin = new Thickness(7, 0, 0, 0);
            apply.Click += delegate { CommitLocation(); };
            DockPanel.SetDock(apply, Dock.Right);
            entry.Children.Add(apply);
            locationInput.MaxLength = 160;
            locationInput.ToolTip = "City name or latitude, longitude";
            BindCommit(locationInput, CommitLocation);
            entry.Children.Add(locationInput);
            weatherPanel.Children.Add(entry);
            WrapPanel details = new WrapPanel { Margin = new Thickness(0, 5, 0, 0) };
            TextBlock help = Text("City or coordinates", 12, Muted);
            help.Margin = new Thickness(0, 0, 10, 0);
            details.Children.Add(help);
            Button credit = ButtonBase(Text("Weather by Open-Meteo ↗", 12, Mint), "Open Open-Meteo website", Clear, Clear, new Thickness(3, 2, 3, 2));
            credit.Click += delegate
            {
                try { Process.Start(new ProcessStartInfo("https://open-meteo.com/") { UseShellExecute = true }); }
                catch (System.ComponentModel.Win32Exception) { ShowFeedback("Open-Meteo’s website is https://open-meteo.com/"); }
            };
            details.Children.Add(credit);
            weatherPanel.Children.Add(details);
            DockPanel unitRow = new DockPanel { Margin = new Thickness(0, 7, 0, 0) };
            unitChoice.ItemsSource = new[] { "Celsius (°C)", "Fahrenheit (°F)" };
            unitChoice.Width = 145;
            unitChoice.SelectionChanged += delegate
            {
                if (refreshing || unitChoice.SelectedIndex < 0) return;
                settings.WeatherUnit = unitChoice.SelectedIndex == 1 ? "F" : "C";
                changed("weather-unit");
            };
            DockPanel.SetDock(unitChoice, Dock.Right);
            unitRow.Children.Add(unitChoice);
            unitRow.Children.Add(Text("Temperature unit", 13, Muted));
            weatherPanel.Children.Add(unitRow);
        }

        FrameworkElement Footer()
        {
            DockPanel content = new DockPanel();
            StackPanel command = Inline();
            command.Children.Add(visibilityIcon);
            visibilityText.Margin = new Thickness(8, 0, 0, 0);
            command.Children.Add(visibilityText);
            Button visibility = ButtonBase(command, "Show or hide all widgets", CardColor, LineColor, new Thickness(10, 4, 11, 4));
            visibility.Height = 32;
            visibility.ToolTip = "Toggle the whole overlay (Ctrl + Alt + O)";
            visibility.Click += delegate { toggleVisibility(); RefreshState(); };
            DockPanel.SetDock(visibility, Dock.Left);
            content.Children.Add(visibility);
            WrapPanel keys = new WrapPanel { HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Center };
            keys.Children.Add(Shortcut("Studio", "Ctrl + Alt + Space"));
            keys.Children.Add(Shortcut("Visibility", "Ctrl + Alt + O"));
            content.Children.Add(keys);
            return new Border { Child = content, Background = SidebarColor, BorderBrush = LineColor, BorderThickness = new Thickness(0, 1, 0, 0),
                Padding = new Thickness(15, 10, 15, 10) };
        }

        static FrameworkElement Shortcut(string name, string keys)
        {
            StackPanel pair = Inline();
            pair.Margin = new Thickness(10, 2, 0, 2);
            pair.Children.Add(Text(name, 11, Muted));
            TextBlock text = Text(keys, 11, MainText);
            text.FontFamily = Mono;
            pair.Children.Add(new Border { Child = text, BorderBrush = LineColor, BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(4),
                Padding = new Thickness(5, 2, 5, 2), Margin = new Thickness(5, 0, 0, 0) });
            return pair;
        }

        static void BindCommit(TextBox box, Action commit)
        {
            box.LostKeyboardFocus += delegate { commit(); };
            box.KeyDown += delegate(object sender, KeyEventArgs e)
            {
                if (e.Key != Key.Enter) return;
                e.Handled = true;
                commit();
                box.SelectAll();
            };
        }

        void CommitColor(ColorField field, bool panel)
        {
            if (selected == null || refreshing) return;
            string raw = field.Input.Text.Trim().TrimStart('#');
            if (raw.Length == 3)
                raw = new string(new[] { raw[0], raw[0], raw[1], raw[1], raw[2], raw[2] });
            int rgb;
            if (raw.Length != 6 || !int.TryParse(raw, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out rgb))
            {
                field.Input.Text = panel ? selected.Background : selected.Foreground;
                ShowFeedback("Enter a hex color such as #9CE7C4.");
                return;
            }
            string value = "#" + rgb.ToString("X6", CultureInfo.InvariantCulture);
            field.Input.Text = value;
            ShowFeedback("");
            if (string.Equals(panel ? selected.Background : selected.Foreground, value, StringComparison.OrdinalIgnoreCase)) return;
            if (panel) selected.Background = value;
            else selected.Foreground = value;
            SyncColor(field, value, true);
            SyncStyleSelection();
            changed(selected.Id);
        }

        void CommitDimension(bool width)
        {
            if (selected == null || refreshing) return;
            TextBox box = width ? widthInput : heightInput;
            int value;
            int minimum = width ? 160 : 80;
            int maximum = width ? 1600 : 1000;
            if (!int.TryParse(box.Text.Trim(), out value) || value < minimum || value > maximum)
            {
                box.Text = Math.Round(width ? selected.Width : selected.Height).ToString();
                ShowFeedback((width ? "Width" : "Height") + " must be between " + minimum + " and " + maximum + ".");
                return;
            }
            ShowFeedback("");
            if (value == Math.Round(width ? selected.Width : selected.Height)) return;
            if (width) selected.Width = value;
            else selected.Height = value;
            changed(selected.Id);
            box.Text = Math.Round(width ? selected.Width : selected.Height).ToString();
        }

        void CommitLocation()
        {
            if (refreshing || selected == null || selected.Id != "weather") return;
            string value = locationInput.Text.Trim();
            locationInput.Text = value;
            if (value == settings.WeatherLocation) return;
            settings.WeatherLocation = value;
            changed("weather-location");
        }

        public void SelectWidget(string id)
        {
            if (profilePane.Visibility == Visibility.Visible) ShowProfilePane(false);
            WidgetSettings next = settings.Widgets.Find(w => w.Id == id);
            if (next == null || selected == next) return;
            // Clicking a nonactivating widget can select it without moving keyboard focus.
            if (locationInput.IsKeyboardFocused) CommitLocation();
            if (background.Input.IsKeyboardFocused) CommitColor(background, true);
            if (foreground.Input.IsKeyboardFocused) CommitColor(foreground, false);
            if (widthInput.IsKeyboardFocused) CommitDimension(true);
            if (heightInput.IsKeyboardFocused) CommitDimension(false);
            selected = next;
            styleName.Clear();
            ShowFeedback("");
            Sync(true);
            inspectorScroll.ScrollToTop();
        }

        void ShowFeedback(string message, bool success = false)
        {
            feedback.Text = message;
            feedback.Foreground = success ? Mint : Paint("#FFC7A7");
            feedback.Visibility = message.Length == 0 ? Visibility.Collapsed : Visibility.Visible;
        }

        public void RefreshState()
        {
            RefreshProfileBadge();
            Sync(false);
        }

        void Sync(bool force)
        {
            refreshing = true;
            try
            {
                count.Text = settings.Widgets.Count(w => w.Enabled) + "/" + settings.Widgets.Count;
                foreach (WidgetSettings widget in settings.Widgets)
                {
                    WidgetRow item;
                    if (!rows.TryGetValue(widget.Id, out item)) continue;
                    bool active = widget == selected;
                    item.Surface.Background = active ? DarkMint : Clear;
                    item.Surface.BorderBrush = active ? Paint("#395545") : Clear;
                    item.Name.Foreground = active ? Mint : MainText;
                    item.Toggle.IsChecked = widget.Enabled;
                    item.Toggle.ToolTip = (widget.Enabled ? "Disable " : "Enable ") + widget.Title;
                }
                visibilityText.Text = settings.Visible ? "Hide overlay" : "Show overlay";
                if (force || !object.Equals(visibilityIcon.Tag, settings.Visible))
                {
                    visibilityIcon.Tag = settings.Visible;
                    visibilityIcon.Child = MakeIcon(settings.Visible ? "eye-off" : "eye", Mint, 17);
                }
                if (selected == null) return;
                if (force || widgetHeading.Text != selected.Title)
                {
                    widgetIcon.Child = MakeIcon(selected.Id, Mint, 23);
                    widgetHeading.Text = selected.Title;
                }
                SyncColor(background, selected.Background, force);
                SyncColor(foreground, selected.Foreground, force);
                SyncStyleSelection();
                SyncFontSelection();
                noPanel.IsChecked = selected.TransparentBackground;
                panelColorRow.IsEnabled = !selected.TransparentBackground;
                panelColorRow.Opacity = selected.TransparentBackground ? .48 : 1;
                layoutHint.Text = selected.TransparentBackground
                    ? "Drag visible text or an icon to move. Hold Shift and drag to resize."
                    : "Drag the widget to move. Drag its lower-right corner to resize.";
                alpha.Value = Math.Round(selected.Opacity * 100);
                opacityReadout.Text = Math.Round(alpha.Value) + "%";
                if (force || !widthInput.IsKeyboardFocused) widthInput.Text = Math.Round(selected.Width).ToString();
                if (force || !heightInput.IsKeyboardFocused) heightInput.Text = Math.Round(selected.Height).ToString();
                weatherPanel.Visibility = selected.Id == "weather" ? Visibility.Visible : Visibility.Collapsed;
                networkPanel.Visibility = selected.Id == "network" ? Visibility.Visible : Visibility.Collapsed;
                if (selected.Id == "network") networkUnitChoice.SelectedValue = selected.NetworkUnit;
                sensorPanel.Visibility = selected.Id == "temps" ? Visibility.Visible : Visibility.Collapsed;
                bool hasLog = !String.IsNullOrEmpty(settings.IcueSensorLog);
                sensorLogName.Text = hasLog ? System.IO.Path.GetFileName(settings.IcueSensorLog) : "CPU sensor";
                sensorLogName.ToolTip = hasLog ? settings.IcueSensorLog : null;
                resetSensorLog.Visibility = hasLog ? Visibility.Visible : Visibility.Collapsed;
                if (selected.Id == "temps")
                    directSensorSetup.Visibility = SensorSetup.Supported && !SensorSetup.Installed ? Visibility.Visible : Visibility.Collapsed;
                if (force || !locationInput.IsKeyboardFocused) locationInput.Text = settings.WeatherLocation ?? "";
                unitChoice.SelectedIndex = settings.WeatherUnit == "F" ? 1 : 0;
                clockPanel.Visibility = selected.Id == "clock" ? Visibility.Visible : Visibility.Collapsed;
                clockDate.IsChecked = selected.ShowClockDate;
                notePanel.Visibility = selected.Id == "note" ? Visibility.Visible : Visibility.Collapsed;
                if (selected.Id == "note" && noteInput.Text != (settings.NoteText ?? "")) noteInput.Text = settings.NoteText ?? "";
            }
            finally { refreshing = false; }
        }

        void SyncStyleSelection()
        {
            if (selected == null) return;
            var current = styleChoice.SelectedItem as WidgetPreset;
            bool previous = refreshing;
            refreshing = true;
            try
            {
                if (!MatchesStyle(current))
                    styleChoice.SelectedItem = styleChoice.Items.OfType<WidgetPreset>().FirstOrDefault(MatchesStyle);
                SyncFavoriteButton();
            }
            finally { refreshing = previous; }
        }

        bool MatchesStyle(WidgetPreset preset)
        {
            return preset != null && preset.StyleId == selected.StyleId
                && String.Equals(preset.FontName, selected.FontName, StringComparison.OrdinalIgnoreCase)
                && String.Equals(preset.Background, selected.Background, StringComparison.OrdinalIgnoreCase)
                && String.Equals(preset.Foreground, selected.Foreground, StringComparison.OrdinalIgnoreCase)
                && preset.TransparentBackground == selected.TransparentBackground;
        }

        static void SyncColor(ColorField field, string color, bool force)
        {
            if (force || !field.Input.IsKeyboardFocused) field.Input.Text = color;
            foreach (KeyValuePair<string, Button> item in field.Swatches)
            {
                bool active = string.Equals(item.Key, color, StringComparison.OrdinalIgnoreCase);
                item.Value.BorderBrush = active ? Mint : LineColor;
                item.Value.BorderThickness = new Thickness(active ? 2 : 1);
            }
        }
    }
}
