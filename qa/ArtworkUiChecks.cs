using System;
using System.IO;
using System.Reflection;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Media.Media3D;
using WestiePet;

static class ArtworkUiChecks
{
    static readonly BindingFlags Private = BindingFlags.Instance | BindingFlags.NonPublic;
    static T Field<T>(object value, string name) { return (T)value.GetType().GetField(name, Private).GetValue(value); }
    static void Require(bool condition, string message) { if (!condition) throw new Exception(message); }
    static void Invoke(PetWindow pet, string name, params object[] args) { typeof(PetWindow).GetMethod(name, Private).Invoke(pet, args); }

    [STAThread]
    static int Main()
    {
        string root = AppDomain.CurrentDomain.BaseDirectory;
        string path = Path.Combine(root, "小白.settings.xml"), temp = path + ".tmp";
        byte[] old = File.Exists(path) ? File.ReadAllBytes(path) : null, oldTemp = File.Exists(temp) ? File.ReadAllBytes(temp) : null;
        Application app = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
        PetWindow pet = null;
        try
        {
            string output = Path.Combine(root, "hd-preview"); Directory.CreateDirectory(output);
            PetSettings settings = new PetSettings { Breed = "corgi", Roam = true, Size = 1 };
            settings.Corgi.Affection = 7; settings.Corgi.Treats = 9;
            settings.Westie.Affection = 2; settings.Westie.Treats = 3;
            pet = new PetWindow(settings, true, true, false); pet.Opacity = 0; pet.Show(); pet.UpdateLayout();
            Invoke(pet, "ShowHome");
            Window home = Field<Window>(pet, "home"); home.Opacity = 0; home.UpdateLayout();
            ListBox choice = Field<ListBox>(pet, "breedChoice");
            TextBox petName = Field<TextBox>(pet, "homePetName");
            Require(choice.SelectedIndex == 1 && choice.Items.Count == 2, "Home must restore the selected companion card.");
            CheckIdentity(pet, "橘子", 7, 9);
            Require(home.Title == "橘子的小窝" && !home.Topmost, "Home title must follow the selected pet without inheriting pet always-on-top.");
            Require(!Field<CheckBox>(pet, "roamOption").IsVisible && settings.Roam, "Corgi must hide roaming without losing Westie's preference.");
            CheckCards(pet);
            CheckMenu(pet, false);
            RenderHome(pet, output, "home-corgi.png");

            choice.SelectedIndex = 0;
            CheckIdentity(pet, "小白", 2, 3);
            Require(Field<WestieModel>(pet, "model").Breed == "westie" && Field<CheckBox>(pet, "roamOption").IsVisible,
                "Selecting the Westie card must restore its model and roaming option.");
            CheckCards(pet);
            CheckMenu(pet, true);
            RenderHome(pet, output, "home-westie.png");
            CheckWindowPreferences(pet, settings);
            choice.SelectedIndex = 1;
            CheckIdentity(pet, "橘子", 7, 9);
            WestieModel corgi = Field<WestieModel>(pet, "model");
            Viewport3D preview = Field<Viewport3D>(pet, "homePreview"), desktop = Field<Viewport3D>(pet, "viewport");
            Require(ReferenceEquals(((ModelVisual3D)preview.Children[0]).Content, corgi.Scene)
                && ReferenceEquals(((ModelVisual3D)desktop.Children[0]).Content, corgi.Scene), "Partner cards must synchronize desktop and home scenes.");
            Require(Field<TextBlock>(pet, "homeBreedDescription").Text.Contains("玩球")
                && !Field<TextBlock>(pet, "homeBreedDescription").Text.Contains("动画"), "Home copy must describe the companion.");
            Require(Field<Button>(pet, "homeSleepButton").Content as string == "睡觉", "Sleep action must start awake.");
            Field<Button>(pet, "toolbarSleepButton").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Require(Field<Button>(pet, "homeSleepButton").Content as string == "叫醒"
                && Field<Button>(pet, "toolbarSleepButton").Content as string == "叫醒", "Both sleep buttons must reflect sleeping state.");
            Field<Button>(pet, "homeSleepButton").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Require(Field<Button>(pet, "toolbarSleepButton").Content as string == "睡觉", "Waking from home must update the desktop action.");

            // Change identity without first generating a focus-loss event. Both
            // selection paths must commit the old pet before showing the next one.
            choice.SelectedIndex = 0;
            petName.Text = "雪团";
            choice.SelectedIndex = 1;
            Require(settings.Westie.Name == "雪团" && settings.Corgi.Name == "橘子", "Card selection must not copy the edited name to the next pet.");
            Invoke(pet, "Act", "feed");
            choice.SelectedIndex = 0;
            Invoke(pet, "Act", "pet"); Invoke(pet, "Act", "feed");
            CheckIdentity(pet, "雪团", 3, 4);
            petName.Text = "云朵";
            SelectFromMenu(pet, 1);
            Require(choice.SelectedIndex == 1 && settings.Westie.Name == "云朵", "The real context menu must commit the old name and synchronize the real card selector.");
            CheckIdentity(pet, "橘子", 7, 10);
            SelectFromMenu(pet, 0);
            CheckIdentity(pet, "云朵", 3, 4);
            Require(settings.Corgi.Name == "橘子" && settings.Corgi.Affection == 7 && settings.Corgi.Treats == 10,
                "Interactions and menu switching must preserve the other companion's independent record.");

            petName.Text = "  雪球  ";
            home.Close();
            Require(settings.Westie.Name == "雪球" && pet.Title.StartsWith("雪球 · ")
                && (Field<Button>(pet, "toolbarPetButton").ToolTip as string).Contains("雪球"),
                "Closing home must commit the pending name and refresh desktop labels.");
            Invoke(pet, "ShowHome");
            home = Field<Window>(pet, "home"); home.Opacity = 0; home.UpdateLayout();
            CheckIdentity(pet, "雪球", 3, 4); CheckCards(pet);
            // Exercise main-window shutdown while the home editor still has an
            // uncommitted change. Verification windows only persist in memory.
            Field<TextBox>(pet, "homePetName").Text = "雪球朋友";
            pet.Close(); pet = null;
            Require(settings.Westie.Name == "雪球朋友", "Quitting with home open must commit its pending name.");
            settings.Save();
            PetSettings loaded = PetSettings.Load();
            Require(loaded.Breed == "westie" && loaded.Westie.Name == "雪球朋友" && loaded.Westie.Affection == 3 && loaded.Westie.Treats == 4
                && loaded.Corgi.Name == "橘子" && loaded.Corgi.Affection == 7 && loaded.Corgi.Treats == 10 && loaded.Roam,
                "Edited names, independent interaction totals and shared preferences must survive save/reload.");
            Console.WriteLine("PASS: companion portraits, selection, real menu synchronization, edited names, independent counters, sleep labels, close and reload.");
            return 0;
        }
        catch (Exception error) { Console.WriteLine("ARTWORK_UI_ERROR: " + error); return 1; }
        finally
        {
            if (pet != null) pet.Close(); app.Shutdown(); Restore(path, old); Restore(temp, oldTemp);
        }
    }

    static void CheckWindowPreferences(PetWindow pet, PetSettings settings)
    {
        CheckBox roam = Field<CheckBox>(pet, "roamOption");
        Invoke(pet, "Act", "walk");
        ClickMenu(pet, "自由散步");
        Require(!settings.Roam && roam.IsChecked == false && Field<string>(pet, "mode") == "idle",
            "The context-menu roaming toggle must stop walking and synchronize the open home checkbox.");
        roam.IsChecked = true; roam.RaiseEvent(new RoutedEventArgs(CheckBox.ClickEvent));
        Require(settings.Roam, "One click in home must re-enable roaming after a menu toggle.");
        Invoke(pet, "Act", "walk");
        PressKey(pet, Key.R);
        Require(!settings.Roam && roam.IsChecked == false && Field<string>(pet, "mode") == "idle",
            "R must stop the current walk immediately and synchronize home.");
        PressKey(pet, Key.R);
        Require(settings.Roam && roam.IsChecked == true, "R must re-enable roaming in settings and home.");
        ListBox choice = Field<ListBox>(pet, "breedChoice");
        choice.SelectedIndex = 1; PressKey(pet, Key.R);
        Require(settings.Roam && roam.Visibility == Visibility.Collapsed,
            "Corgi's unsupported shortcut must preserve Westie's roaming preference.");
        choice.SelectedIndex = 0;
        Require(roam.IsChecked == true, "Switching back must restore the roaming checkbox.");

        Slider size = FindVisual<Slider>(Field<Window>(pet, "home"));
        Require(size != null, "The real home size slider must exist.");
        Invoke(pet, "ChangeSize", .6, false);
        ClickMenu(pet, "变大"); ClickMenu(pet, "变大");
        Require(Math.Abs(settings.Size - .8) < .00001 && Math.Abs(size.Value - .8) < .00001,
            "Menu size changes must synchronize the open home slider.");
        SilhouetteHitArea pointer = Field<SilhouetteHitArea>(pet, "pointerHitArea");
        pointer.RaiseEvent(new MouseWheelEventArgs(Mouse.PrimaryDevice, Environment.TickCount, -120) { RoutedEvent = Mouse.MouseWheelEvent });
        Require(Math.Abs(settings.Size - .7) < .00001 && Math.Abs(size.Value - .7) < .00001,
            "Wheel size changes must synchronize the open home slider.");
        Slider.IncreaseSmall.Execute(null, size);
        Require(Math.Abs(settings.Size - .71) < .00001 && Math.Abs(pet.Width - 320 * .71) < .00001,
            "A slider step after a desktop resize must continue from the current size.");
        size.Value = .733;
        Require(Math.Abs(settings.Size - .73) < .00001 && Math.Abs(size.Value - .73) < .00001,
            "Slider rounding must settle on the saved size without event recursion.");
        Invoke(pet, "ChangeSize", 1.0, false);
        Console.WriteLine("PASS: menu, keyboard, wheel and home controls synchronize roaming and size; unsupported Corgi roaming preserves preferences.");
    }

    static T FindVisual<T>(DependencyObject parent) where T : DependencyObject
    {
        T match = parent as T; if (match != null) return match;
        for (int i = 0; i < VisualTreeHelper.GetChildrenCount(parent); i++)
        { match = FindVisual<T>(VisualTreeHelper.GetChild(parent, i)); if (match != null) return match; }
        return null;
    }

    static void PressKey(PetWindow pet, Key key)
    {
        pet.RaiseEvent(new KeyEventArgs(Keyboard.PrimaryDevice, PresentationSource.FromVisual(pet), Environment.TickCount, key)
            { RoutedEvent = Keyboard.KeyDownEvent });
    }

    static void ClickMenu(PetWindow pet, string title)
    {
        foreach (object entry in OpenMenu(pet).Items)
        {
            MenuItem item = entry as MenuItem;
            if (item != null && item.Header as string == title)
            { item.RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent, item)); return; }
        }
        throw new Exception("Menu item is missing: " + title);
    }

    static void CheckIdentity(PetWindow pet, string name, int affection, int treats)
    {
        string status = Field<TextBlock>(pet, "homeStatus").Text;
        Require(Field<TextBox>(pet, "homePetName").Text == name && pet.Title.StartsWith(name + " · ")
            && status.Contains("摸摸 " + affection + " 次") && status.Contains("小饼干 " + treats + " 块"),
            "Active companion identity or counts are wrong: " + name + "; " + status);
    }

    static void CheckCards(PetWindow pet)
    {
        ListBox choice = Field<ListBox>(pet, "breedChoice");
        TextBlock[] names = Field<TextBlock[]>(pet, "companionNames"), details = Field<TextBlock[]>(pet, "companionDetails");
        for (int index = 0; index < 2; index++)
        {
            ListBoxItem item = (ListBoxItem)choice.Items[index];
            Image portrait = (Image)((Border)((Grid)item.Content).Children[0]).Child;
            BitmapSource bitmap = portrait.Source as BitmapSource;
            Require(bitmap != null && bitmap.PixelWidth == 112 && bitmap.PixelHeight == 112, "Both partner portraits must be embedded in the compiled application.");
            Require(!string.IsNullOrEmpty(names[index].Text) && details[index].Text.Contains("陪伴中") == (index == choice.SelectedIndex),
                "Exactly the selected companion card must display the active status.");
            Require(System.Windows.Automation.AutomationProperties.GetName(item).Contains(names[index].Text),
                "Card accessible names must follow the saved companion name.");
        }
    }

    static ContextMenu OpenMenu(PetWindow pet)
    {
        Invoke(pet, "OpenMenu");
        ContextMenu menu = Field<ContextMenu>(pet, "petContextMenu");
        Require(menu != null, "Production context menu must open.");
        menu.IsOpen = false;
        return menu;
    }

    static void SelectFromMenu(PetWindow pet, int index)
    {
        ContextMenu menu = OpenMenu(pet);
        foreach (object entry in menu.Items)
        {
            MenuItem item = entry as MenuItem;
            if (item == null || item.Header as string != "换个伙伴") continue;
            MenuItem target = (MenuItem)item.Items[index];
            target.RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent, target));
            return;
        }
        throw new Exception("Partner submenu is missing.");
    }

    static void CheckMenu(PetWindow pet, bool canRoam)
    {
        ContextMenu menu = OpenMenu(pet);
        bool roam = false, feed = false, topmost = false;
        foreach (object entry in menu.Items)
        {
            MenuItem item = entry as MenuItem;
            if (item == null) continue;
            if (item.Header as string == "自由散步") roam = item.IsCheckable && item.InputGestureText == "R";
            if (item.Header as string == "喂食") feed = item.InputGestureText == "F";
            if (item.Header as string == "始终在最上面") topmost = item.IsCheckable && item.IsChecked;
        }
        Require(roam == canRoam && feed && topmost, "Context menu must expose supported actions, aligned shortcuts and standard checked settings.");
    }

    static void RenderHome(PetWindow pet, string output, string file)
    {
        Window home = Field<Window>(pet, "home");
        WestieModel model = Field<WestieModel>(pet, "model");
        for (int i = 0; i < 40; i++) model.Animate(i / 30.0, "idle", i / 30.0);
        ScrollViewer scroll = (ScrollViewer)home.Content;
        scroll.ScrollToTop(); home.UpdateLayout(); Save(scroll, home.Background, Path.Combine(output, file));
        scroll.ScrollToEnd(); home.UpdateLayout(); Save(scroll, home.Background, Path.Combine(output, file.Replace(".png", "-settings.png")));
        scroll.ScrollToTop(); home.UpdateLayout();
        StackPanel page = (StackPanel)scroll.Content;
        Grid stage = null;
        foreach (object child in page.Children) { Grid candidate = child as Grid; if (candidate != null && candidate.Height == 174) stage = candidate; }
        // Native window dimensions round to device pixels (714 DIPs becomes
        // 714.4 at 125% scale). Accept at most one physical pixel of rounding.
        PresentationSource source = PresentationSource.FromVisual(home);
        double pixel = source == null ? 1 : source.CompositionTarget.TransformFromDevice.M22;
        Require(stage != null && home.ActualHeight <= 714 + pixel + .001
            && Field<TextBlock>(pet, "homeTitle").FontSize >= 24
            && Field<TextBox>(pet, "homePetName").FontSize >= 14,
            "Home must retain a compact preview and readable identity typography; stage=" + (stage != null)
            + ", height=" + home.ActualHeight + ", title=" + Field<TextBlock>(pet, "homeTitle").FontSize
            + ", name=" + Field<TextBox>(pet, "homePetName").FontSize + ".");
    }

    static void Restore(string path, byte[] data) { if (data == null) { if (File.Exists(path)) File.Delete(path); } else File.WriteAllBytes(path, data); }
    static void Save(FrameworkElement element, Brush background, string path)
    {
        int width = (int)Math.Ceiling(element.ActualWidth), height = (int)Math.Ceiling(element.ActualHeight);
        RenderTargetBitmap bitmap = new RenderTargetBitmap(width, height, 96, 96, PixelFormats.Pbgra32);
        DrawingVisual backdrop = new DrawingVisual();
        using (DrawingContext drawing = backdrop.RenderOpen()) drawing.DrawRectangle(background, null, new Rect(0, 0, width, height));
        bitmap.Render(backdrop); bitmap.Render(element);
        PngBitmapEncoder png = new PngBitmapEncoder(); png.Frames.Add(BitmapFrame.Create(bitmap)); using (FileStream file = File.Create(path)) png.Save(file);
    }
}
