using Avalonia.Controls;
using Avalonia;
using Avalonia.Interactivity;
using Avalonia.Media.Imaging;
using Vic3ModManager.Essentials;
using Vic3ModManager.Windows;

namespace Vic3ModManager;

public partial class MainWindow
{
    internal async Task<int> RunSmokeTestAsync()
    {
        bool useBundledFfmpeg = Environment.GetEnvironmentVariable("VIC3_UI_TEST_BUNDLED_FFMPEG") == "1";
        string? originalSystemPath = Environment.GetEnvironmentVariable("PATH");
        try
        {
            if (useBundledFfmpeg)
                Environment.SetEnvironmentVariable("PATH", Path.Combine(Path.GetDirectoryName(Projects.DirectoryPath)!, "empty-path"));
            await Task.Delay(350);
            home.SetDraft(new ProjectDraft("Smoke Test Alpha", "Initial project", "1.0", GameLanguages.DefaultLanguages.English));
            await CreateProjectAsync(home.ReadDraft());
            Check(ModManager.CurrentMod?.Name == "Smoke Test Alpha" && File.Exists(Projects.GetPath("Smoke Test Alpha")), "Project creation");

            home.SetDraft(new ProjectDraft("Smoke Test Renamed", "Updated metadata", "1.1", GameLanguages.DefaultLanguages.Russian));
            Check(home.HasPendingChanges, "Unsaved metadata detection");
            await SaveProjectAsync();
            Check(!home.HasPendingChanges && !File.Exists(Projects.GetPath("Smoke Test Alpha")) &&
                Projects.Load("Smoke_Test_Renamed").DefaultLanguage == GameLanguages.DefaultLanguages.Russian, "Metadata update and save");
            await TestAssistantAsync();
            Mod first = ModManager.CurrentMod!;

            await BeginNewProjectAsync();
            home.SetDraft(new ProjectDraft("Smoke Test Beta", "Second project", "1.0", GameLanguages.DefaultLanguages.English));
            await CreateProjectAsync(home.ReadDraft());
            Mod second = ModManager.CurrentMod!;
            Check(ModManager.AllMods.Count == 2, "Multiple loaded projects");
            await OpenSavedProjectAsync("Smoke_Test_Renamed");
            Check(ModManager.CurrentMod == first, "Open saved project");
            ProjectChooser.SelectedItem = second;
            await Task.Delay(100);
            Check(ModManager.CurrentMod == second, "Project chooser switching");

            Navigate("Music Manager");
            Check(currentPage == "Music Manager" && PageHost.Content == musicManager && musicManager.SelectedAlbum is null, "Music Manager navigation and empty album state");
            var newAlbumTitle = musicManager.FindControl<TextBox>("NewAlbumTitle")!;
            var createAlbum = musicManager.FindControl<Button>("CreateAlbumButton")!;
            var albumTitle = musicManager.FindControl<TextBox>("AlbumTitleInput")!;
            var renameAlbum = musicManager.FindControl<Button>("RenameAlbumButton")!;
            var albumsList = musicManager.FindControl<ListBox>("AlbumsList")!;
            var deleteAlbum = musicManager.FindControl<Button>("DeleteAlbumButton")!;
            var coverImage = musicManager.FindControl<Image>("CoverPreviewImage")!;
            var coverPlaceholder = musicManager.FindControl<Image>("CoverPlaceholder")!;
            var coverInfo = musicManager.FindControl<TextBlock>("CoverInfo")!;
            var removeCover = musicManager.FindControl<Button>("RemoveCoverButton")!;

            newAlbumTitle.Text = "First album";
            createAlbum.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Check(musicManager.SelectedAlbum?.Id == "First_album" && HasUnsavedChanges, "Create and select album");
            Check(coverImage.Source is null && coverPlaceholder.IsVisible && !removeCover.IsEnabled, "New album has a cover placeholder");
            await TestInterfaceLanguagesAsync();
            albumTitle.Text = "Renamed album";
            renameAlbum.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Check(musicManager.SelectedAlbum?.Id == "First_album" && musicManager.SelectedAlbum.Title.ToString() == "Renamed album", "Rename keeps album ID");
            await SaveProjectAsync();
            Check(!HasUnsavedChanges && Projects.Load("Smoke_Test_Beta").MusicAlbums[0].Title.ToStringByLanguage("English") == "Renamed album", "Save album changes");

            newAlbumTitle.Text = "Second album";
            createAlbum.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            albumsList.SelectedIndex = 0;
            Check(musicManager.SelectedAlbum?.Id == "First_album", "Select first album");
            albumsList.SelectedIndex = 1;
            Check(musicManager.SelectedAlbum?.Id == "Second_album", "Select second album");
            deleteAlbum.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            await CompleteDialogAsync(DialogChoice.Cancel);
            Check(ModManager.CurrentMod!.MusicAlbums.Count == 2, "Cancel album deletion");
            deleteAlbum.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            await CompleteDialogAsync(DialogChoice.Confirm);
            Check(musicManager.SelectedAlbum?.Id == "First_album", "Deleting selected album selects remaining album");
            deleteAlbum.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            await CompleteDialogAsync(DialogChoice.Confirm);
            Check(musicManager.SelectedAlbum is null && musicManager.VisibleTrackCount == 0 && HasUnsavedChanges, "Delete final album");

            ProjectChooser.SelectedItem = first;
            await CompleteDialogAsync(DialogChoice.Cancel);
            Check(ModManager.CurrentMod == second && HasUnsavedChanges, "Cancel project switch preserves dirty album edits");
            ProjectChooser.SelectedItem = first;
            await CompleteDialogAsync(DialogChoice.Discard);
            Check(ModManager.CurrentMod == first, "Discard permits project switch");
            ProjectChooser.SelectedItem = ModManager.AllMods.First(mod => mod.Name == "Smoke Test Beta");
            for (int attempt = 0; busy && attempt < 100; attempt++) await Task.Delay(50);
            Check(musicManager.SelectedAlbum?.Id == "First_album" && !HasUnsavedChanges && ModManager.CurrentMod!.MusicAlbums.Count == 1, "Discard restores saved album contents");
            Navigate("Localization Manager");
            Check(PageHost.Content == localizationManager && localizationManager.VisibleKeyCount == 1, "Localization Manager navigation");
            Navigate("Export");
            Check(PageHost.Content == exportPage && !exportPage.FindControl<Button>("BeginExportButton")!.IsEnabled,
                "Export Manager navigation and empty project validation");
            Navigate("Home");
            Check(PageHost.Content == home, "Return to Home");

            await TestVirtualizedTranslationsAsync();
            await OpenSavedProjectAsync("Smoke_Test_Beta");
            string externalPath = Path.Combine(Path.GetDirectoryName(Projects.DirectoryPath)!, "external.json");
            ProjectStore.SaveToFile(new Mod("Smoke External", "External project", "1.0"), externalPath);
            await OpenExternalProjectAsync(externalPath);
            Check(ModManager.CurrentMod?.Name == "Smoke External" && File.Exists(Projects.GetPath("Smoke External")), "External JSON opening");

            string? source = Environment.GetEnvironmentVariable("VIC3_UI_TEST_MOD_DIRECTORY");
            if (!string.IsNullOrWhiteSpace(source))
            {
                InstalledMusicMod? discovered = home.InstalledMods.FirstOrDefault(mod => SamePath(mod.DirectoryPath, Path.GetFullPath(source)));
                Check(discovered is not null, "Installed Workshop discovery");
                var installedModsList = home.FindControl<ComboBox>("InstalledModsList")!;
                var installedThumbnail = home.FindControl<Image>("InstalledThumbnailImage")!;
                var projectThumbnail = home.FindControl<Image>("ProjectThumbnailImage")!;
                installedModsList.SelectedItem = discovered;
                Check(installedThumbnail.Source is Bitmap && home.FindControl<TextBlock>("InstalledThumbnailStatus")!.Text == "700 × 700 px",
                    "Installed RadioTapok mod thumbnail preview");
                installedModsList.SelectedItem = null;
                Check(installedThumbnail.Source is null, "Clearing installed mod selection clears thumbnail");
                installedModsList.SelectedItem = discovered;
                Button importButton = home.FindControl<Button>("ImportSelectedButton")!;
                Check(importButton.IsEnabled, "Installed mod selection enables import");
                importButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                for (int attempt = 0; busy && attempt < 100; attempt++) await Task.Delay(50);
                Check(!busy, "Installed mod import completes");
                Mod imported = ModManager.CurrentMod!;
                Check(imported.Name == "RadioTapok" && imported.MusicAlbums.Count == 3 &&
                    imported.MusicAlbums.Sum(album => album.Songs.Count) == 33, "RadioTapok import");
                Check(File.Exists(Projects.GetPath(imported.Name)) && Projects.Load("RadioTapok").MusicAlbums.Count == 3,
                    "Imported project saved and reloaded");
                Check(projectThumbnail.Source is Bitmap && home.FindControl<StackPanel>("ProjectThumbnailPanel")!.IsVisible,
                    "Imported mod displays its thumbnail on Home");
                string? thumbnailScreenshot = Environment.GetEnvironmentVariable("VIC3_UI_TEST_THUMBNAIL_SCREENSHOT");
                if (!string.IsNullOrWhiteSpace(thumbnailScreenshot))
                {
                    await Task.Delay(150);
                    var size = new PixelSize((int)Math.Ceiling(MainChrome.Bounds.Width * RenderScaling),
                        (int)Math.Ceiling(MainChrome.Bounds.Height * RenderScaling));
                    using var bitmap = new RenderTargetBitmap(size, new Vector(96 * RenderScaling, 96 * RenderScaling));
                    bitmap.Render(MainChrome);
                    bitmap.Save(thumbnailScreenshot, PngBitmapEncoderOptions.Default);
                }
                await OpenSavedProjectAsync("Smoke_Test_Renamed");
                Check(projectThumbnail.Source is null, "Switching to a project without a thumbnail clears its preview");
                await OpenSavedProjectAsync("RadioTapok");
                Check(projectThumbnail.Source is Bitmap, "Reloading imported RadioTapok restores its thumbnail");
                Navigate("Music Manager");
                Check(musicManager.SelectedAlbum?.Id == "Epoch_of_Empires" && musicManager.VisibleTrackCount == 8, "Imported first album and tracks");
                Check(coverImage.Source is Bitmap && !coverPlaceholder.IsVisible && coverInfo.Text == "800 × 450 px", "First RadioTapok DDS cover preview");
                var firstCover = coverImage.Source;
                albumsList.SelectedIndex = 1;
                Check(musicManager.SelectedAlbum?.Id == "Legacy" && musicManager.VisibleTrackCount == 9, "Select imported second album");
                Check(coverImage.Source is Bitmap && coverImage.Source != firstCover && coverInfo.Text == "800 × 450 px", "Second RadioTapok DDS cover preview");
                var secondCover = coverImage.Source;
                albumsList.SelectedIndex = 2;
                Check(musicManager.SelectedAlbum?.Id == "Covers" && musicManager.VisibleTrackCount == 16, "Select imported third album");
                Check(coverImage.Source is Bitmap && coverImage.Source != secondCover && coverInfo.Text == "800 × 450 px", "Third RadioTapok DDS cover preview");
                string originalTitle = musicManager.SelectedAlbum!.Title.ToString();
                albumTitle.Text = "Temporary renamed covers";
                Check(HasUnsavedChanges, "Track pending album title edit");
                renameAlbum.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                Check(musicManager.SelectedAlbum.Id == "Covers" && musicManager.SelectedAlbum.Title.Key == "Covers", "Imported identifiers retained on rename");
                DiscardProjectChanges();
                albumsList.SelectedIndex = 2;
                Check(musicManager.SelectedAlbum?.Title.ToString() == originalTitle && musicManager.VisibleTrackCount == 16 && !HasUnsavedChanges,
                    "Discard restores imported title and tracks");

                string? audioFixtures = Environment.GetEnvironmentVariable("VIC3_UI_TEST_AUDIO_DIRECTORY");
                if (!string.IsNullOrWhiteSpace(audioFixtures))
                {
                    string audioDirectory = Path.Combine(Path.GetDirectoryName(Projects.DirectoryPath)!, "smoke-audio");
                    Directory.CreateDirectory(audioDirectory);
                    string ogg = Path.Combine(audioDirectory, "New test track.ogg");
                    string mp3 = Path.Combine(audioDirectory, "New test track.mp3");
                    File.Copy(Path.Combine(audioFixtures, "silence.ogg"), ogg);
                    File.Copy(Path.Combine(audioFixtures, "silence.mp3"), mp3);
                    TrackImportResult tracks = await musicManager.ImportTracksAsync([ogg, mp3]);
                    Check(tracks.Tracks.Count == 2 && tracks.Failures.Count == 0 && musicManager.VisibleTrackCount == 18 && HasUnsavedChanges,
                        "Multi-file OGG and MP3 import into RadioTapok");
                    Song addedOgg = tracks.Tracks[0];
                    Song addedMp3 = tracks.Tracks[1];
                    Check(addedOgg.Id != addedMp3.Id && addedOgg.Duration > 0 && addedMp3.Duration > 0 && musicManager.SelectedTrack == addedMp3,
                        "Unique imported track IDs and durations");

                    var trackTitle = musicManager.FindControl<TextBox>("TrackTitleInput")!;
                    var renameTrack = musicManager.FindControl<Button>("RenameTrackButton")!;
                    var removeTrack = musicManager.FindControl<Button>("RemoveTrackButton")!;
                    var trackList = musicManager.FindControl<ListBox>("TracksList")!;
                    string? originalId = addedMp3.Id;
                    string? originalPath = addedMp3.MusicPath;
                    trackTitle.Text = "Renamed test track";
                    renameTrack.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                    Check(addedMp3.Title!.ToStringByLanguage("English") == "Renamed test track" && addedMp3.Id == originalId && addedMp3.MusicPath == originalPath,
                        "Rename track preserves game identifier and path");
                    await SaveProjectAsync();
                    Song savedMp3 = Projects.Load("RadioTapok").MusicAlbums[2].Songs[^1];
                    Check(savedMp3.OriginalPath == mp3 && savedMp3.Title!.ToStringByLanguage("English") == "Renamed test track" && !HasUnsavedChanges,
                        "Save and reopen MP3 track metadata before conversion");

                    File.Delete(mp3);
                    musicManager.RefreshCurrentAlbum();
                    Check(musicManager.FindControl<TextBlock>("TrackSourceLabel")!.Text!.StartsWith("Missing:"), "Missing audio displayed in track editor");
                    await musicManager.RelinkSelectedTrackAsync(ogg);
                    Check(addedMp3.OriginalPath == ogg && addedMp3.Duration == 1 && addedMp3.Id == originalId && addedMp3.MusicPath == originalPath,
                        "Relink missing source preserves definition and updates duration");

                    removeTrack.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                    await CompleteDialogAsync(DialogChoice.Cancel);
                    Check(musicManager.VisibleTrackCount == 18, "Cancel track removal");
                    removeTrack.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                    await CompleteDialogAsync(DialogChoice.Confirm);
                    Check(musicManager.VisibleTrackCount == 17 && musicManager.SelectedTrack == addedOgg, "Remove selected track and retain the other imported track");
                    trackTitle.Text = "Saved via project button";
                    await SaveProjectAsync();
                    Check(Projects.Load("RadioTapok").MusicAlbums[2].Songs[^1].Title!.ToStringByLanguage("English") == "Saved via project button",
                        "Project Save applies pending track title");
                    trackTitle.Text = "Discard this edit";
                    Check(HasUnsavedChanges, "Track title marks project unsaved");
                    DiscardProjectChanges();
                    Check(musicManager.SelectedTrack?.Title?.ToStringByLanguage("English") == "Saved via project button" && !HasUnsavedChanges,
                        "Discard pending track title");

                    removeTrack.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                    await CompleteDialogAsync(DialogChoice.Confirm);
                    await SaveProjectAsync();
                    Check(musicManager.VisibleTrackCount == 16 && Projects.Load("RadioTapok").MusicAlbums.Sum(album => album.Songs.Count) == 33,
                        "Remove temporary test tracks without removing original tracks");
                    trackList.SelectedIndex = 0;
                }
                string? coverFixtures = Environment.GetEnvironmentVariable("VIC3_UI_TEST_COVER_DIRECTORY");
                if (!string.IsNullOrWhiteSpace(coverFixtures))
                {
                    string originalCover = musicManager.SelectedAlbum!.CoverImagePath;
                    string coverDirectory = Path.Combine(Path.GetDirectoryName(Projects.DirectoryPath)!, "smoke-covers");
                    Directory.CreateDirectory(coverDirectory);
                    string png = Path.Combine(coverDirectory, "Replacement.PNG");
                    string jpeg = Path.Combine(coverDirectory, "Replacement.JPEG");
                    string corrupt = Path.Combine(coverDirectory, "Corrupt.png");
                    File.Copy(Path.Combine(coverFixtures, "cover.png"), png);
                    File.Copy(Path.Combine(coverFixtures, "cover.jpg"), jpeg);
                    File.WriteAllText(corrupt, "Not an image");

                    musicManager.SetSelectedCover(png);
                    Check(musicManager.SelectedAlbum.CoverImagePath == png && coverImage.Source is Bitmap &&
                        coverInfo.Text == "160 × 90 px" && HasUnsavedChanges, "Replace DDS with PNG and update preview");
                    var pngPreview = coverImage.Source;
                    await SaveProjectAsync();
                    Mod saved = Projects.Load("RadioTapok");
                    Check(saved.MusicAlbums[2].CoverImagePath == png && !HasUnsavedChanges, "Save replacement cover path");
                    ModManager.ReplaceCurrentMod(saved);
                    albumsList.SelectedIndex = 2;
                    Check(musicManager.SelectedAlbum!.CoverImagePath == png && coverInfo.Text == "160 × 90 px" &&
                        coverImage.Source is Bitmap, "Reload saved PNG cover preview");

                    musicManager.SetSelectedCover(jpeg);
                    Check(musicManager.SelectedAlbum.CoverImagePath == jpeg && coverImage.Source is Bitmap &&
                        coverImage.Source != pngPreview && coverInfo.Text == "160 × 90 px" && HasUnsavedChanges, "Replace PNG with JPEG and update preview");
                    DiscardProjectChanges();
                    albumsList.SelectedIndex = 2;
                    Check(musicManager.SelectedAlbum!.CoverImagePath == png && !HasUnsavedChanges && coverImage.Source is Bitmap,
                        "Discard replacement restores saved PNG cover");

                    musicManager.SetSelectedCover(jpeg);
                    File.Delete(jpeg);
                    musicManager.RefreshCurrentAlbum();
                    Check(musicManager.SelectedAlbum.CoverImagePath == jpeg && coverImage.Source is null && coverPlaceholder.IsVisible &&
                        coverInfo.Text == "Missing cover file" && removeCover.IsEnabled, "Missing cover retains source and shows placeholder");
                    bool rejected = false;
                    try { musicManager.SetSelectedCover(corrupt); }
                    catch (Exception) { rejected = true; }
                    Check(rejected && musicManager.SelectedAlbum.CoverImagePath == jpeg && coverPlaceholder.IsVisible,
                        "Invalid replacement leaves previous cover reference intact");
                    musicManager.SelectedAlbum.CoverImagePath = corrupt;
                    musicManager.RefreshCurrentAlbum();
                    Check(coverImage.Source is null && coverPlaceholder.IsVisible && coverInfo.Text == "Preview unavailable",
                        "Existing unreadable cover displays a placeholder");
                    musicManager.SetSelectedCover(originalCover);
                    Check(musicManager.SelectedAlbum.CoverImagePath == originalCover && coverInfo.Text == "800 × 450 px" && coverImage.Source is Bitmap,
                        "Relink missing cover to original DDS");
                    removeCover.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                    Check(string.IsNullOrEmpty(musicManager.SelectedAlbum.CoverImagePath) && coverPlaceholder.IsVisible &&
                        coverImage.Source is null && File.Exists(originalCover) && HasUnsavedChanges, "Remove album cover reference only");
                    musicManager.SetSelectedCover(originalCover);
                    await SaveProjectAsync();
                    Check(Projects.Load("RadioTapok").MusicAlbums[2].CoverImagePath == originalCover && !HasUnsavedChanges,
                        "Restore original DDS cover and save");
                }
                // Use the real navigation and modal controls so pending titles, model edits and the save button share one workflow.
                albumsList.SelectedIndex = 0;
                string localizationKey = musicManager.SelectedAlbum!.Title.Key;
                string originalEnglish = musicManager.SelectedAlbum.Title.ToStringByLanguage("English");
                albumTitle.Text = "Pending title before localization";
                LocalizationNavigation.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                Check(PageHost.Content == localizationManager && localizationManager.VisibleKeyCount == 36 &&
                    localizationManager.Languages.SequenceEqual(["English", "Russian"]), "RadioTapok localization keys and languages");
                Check(TranslationInput(localizationKey, "English").Text == "Pending title before localization", "Navigation applies pending music title");

                localizationManager.FindControl<Button>("AddLanguageButton")!.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                await CompleteLanguageDialogAsync("French", duplicate: "Russian");
                Check(localizationManager.Languages.SequenceEqual(["English", "Russian", "French"]), "Add language column");
                await Task.Delay(150);
                var tableScroll = localizationManager.FindControl<ScrollViewer>("TableScroll")!;
                var rowsScroll = localizationManager.FindControl<ScrollViewer>("RowsScroll")!;
                Check(rowsScroll.Extent.Height > rowsScroll.Viewport.Height, "Localization rows scroll vertically");
                rowsScroll.Offset = new Vector(0, 100);
                Check(rowsScroll.Offset.Y > 0, "Localization rows can scroll with fixed column headers");
                rowsScroll.Offset = default;
                if (tableScroll.Extent.Width > tableScroll.Viewport.Width)
                {
                    tableScroll.Offset = new Vector(60, 0);
                    Check(tableScroll.Offset.X > 0, "Language columns scroll horizontally");
                    tableScroll.Offset = default;
                }
                string editedTitle = "Temporary localized \"title\" #1";
                TranslationInput(localizationKey, "English").Text = editedTitle;
                TranslationInput(localizationKey, "French").Text = "Époque des empires";
                await Task.Delay(100);
                Check(HasUnsavedChanges && ModManager.CurrentMod!.MusicAlbums[0].Title.ToStringByLanguage("English") == editedTitle &&
                    ModManager.CurrentMod.MusicAlbums[0].Title.ToStringByLanguage("French") == "Époque des empires", "Edit localized values");
                LanguageHeaderButton("French", "Rename").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                await CompleteLanguageDialogAsync("ukrainian");
                Check(localizationManager.Languages.Contains("ukrainian") && !localizationManager.Languages.Contains("French") &&
                    TranslationInput(localizationKey, "ukrainian").Text == "Époque des empires", "Rename language preserving values");
                await SaveProjectAsync();
                Mod locSaved = Projects.Load("RadioTapok");
                Check(locSaved.MusicAlbums[0].Title.ToStringByLanguage("English") == editedTitle &&
                    locSaved.MusicAlbums[0].Title.ToStringByLanguage("ukrainian") == "Époque des empires" && !HasUnsavedChanges,
                    "Save localization without stale music title overwrite");
                ModManager.ReplaceCurrentMod(locSaved);
                Check(localizationManager.VisibleKeyCount == 36 && TranslationInput(localizationKey, "ukrainian").Text == "Époque des empires",
                    "Reload saved localization column");
                string locExport = Path.Combine(Path.GetDirectoryName(Projects.DirectoryPath)!, "localized-radiotapok");
                await new ModExporter().ExportAsync(ProjectStore.Copy(ModManager.CurrentMod!), locExport);
                ModImportResult locRoundtrip = new ModImporter().Import(locExport);
                Check(locRoundtrip.Warnings.Count == 0 && locRoundtrip.Project.MusicAlbums[0].Title.ToStringByLanguage("English") == editedTitle &&
                    locRoundtrip.Project.MusicAlbums[0].Title.ToStringByLanguage("ukrainian") == "Époque des empires" &&
                    locRoundtrip.Project.MusicAlbums.Sum(album => album.Songs.Count) == 33, "Export and reimport localized RadioTapok");

                MusicNavigation.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                Check(albumTitle.Text == editedTitle && !HasUnsavedChanges, "Music Manager displays edited localization");
                LocalizationNavigation.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                LanguageHeaderButton("English", "Rename").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                await CompleteLanguageDialogAsync("Brazilian Portuguese");
                Check(ModManager.CurrentMod!.DefaultLanguage == GameLanguages.DefaultLanguages.BrazilianPortuguese &&
                    home.ReadDraft().DefaultLanguage == GameLanguages.DefaultLanguages.BrazilianPortuguese &&
                    TranslationInput(localizationKey, "Brazilian Portuguese").Text == editedTitle, "Rename default language synchronizes Home");
                LanguageHeaderButton("Brazilian Portuguese", "Rename").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                await CompleteLanguageDialogAsync("English");
                Check(ModManager.CurrentMod!.DefaultLanguage == GameLanguages.DefaultLanguages.English, "Restore default language");
                LanguageHeaderButton("ukrainian", "Delete").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                await CompleteDialogAsync(DialogChoice.Cancel);
                Check(localizationManager.Languages.Contains("ukrainian"), "Cancel language deletion");
                LanguageHeaderButton("ukrainian", "Delete").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                await CompleteDialogAsync(DialogChoice.Confirm);
                Check(localizationManager.Languages.SequenceEqual(["English", "Russian"]) &&
                    !LocalizationEditor.GetRows(ModManager.CurrentMod!).Any(row => row.Translations.ContainsKey("ukrainian")), "Delete language from every key");
                DiscardProjectChanges();
                Check(localizationManager.Languages.Contains("ukrainian") && !HasUnsavedChanges, "Discard restores deleted localization column");
                LanguageHeaderButton("ukrainian", "Delete").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                await CompleteDialogAsync(DialogChoice.Confirm);
                TranslationInput(localizationKey, "English").Text = originalEnglish;
                await Task.Delay(100);
                await SaveProjectAsync();
                Check(LocalizationEditor.GetLanguages(Projects.Load("RadioTapok")).SequenceEqual(["English", "Russian"]) && !HasUnsavedChanges,
                    "Restore original RadioTapok languages and title");
                string? localizationScreenshot = Environment.GetEnvironmentVariable("VIC3_UI_TEST_LOCALIZATION_SCREENSHOT");
                if (!string.IsNullOrWhiteSpace(localizationScreenshot))
                {
                    await Task.Delay(150);
                    var size = new PixelSize((int)Math.Ceiling(MainChrome.Bounds.Width * RenderScaling),
                        (int)Math.Ceiling(MainChrome.Bounds.Height * RenderScaling));
                    using var bitmap = new RenderTargetBitmap(size, new Vector(96 * RenderScaling, 96 * RenderScaling));
                    bitmap.Render(MainChrome);
                    bitmap.Save(localizationScreenshot, PngBitmapEncoderOptions.Default);
                }
                Navigate("Music Manager");
            }

            string? screenshot = Environment.GetEnvironmentVariable("VIC3_UI_TEST_SCREENSHOT");
            if (!string.IsNullOrWhiteSpace(screenshot))
            {
                await Task.Delay(150);
                var size = new PixelSize((int)Math.Ceiling(MainChrome.Bounds.Width * RenderScaling),
                    (int)Math.Ceiling(MainChrome.Bounds.Height * RenderScaling));
                using var bitmap = new RenderTargetBitmap(size, new Vector(96 * RenderScaling, 96 * RenderScaling));
                bitmap.Render(MainChrome);
                bitmap.Save(screenshot, PngBitmapEncoderOptions.Default);
            }

            OpenSettings();
            var autoSave = Settings.FindControl<CheckBox>("AutoSaveSettings")!;
            var ask = Settings.FindControl<CheckBox>("AskForConversionConfirm")!;
            var language = Settings.FindControl<ComboBox>("LanguageComboBox")!;
            autoSave.IsChecked = false;
            ask.IsChecked = false;
            language.SelectedItem = ((IEnumerable<GameLanguageOption>)language.ItemsSource!).First(option => option.Value == GameLanguages.DefaultLanguages.French);
            string? ffmpegDirectory = Environment.GetEnvironmentVariable("VIC3_UI_TEST_FFMPEG_DIRECTORY");
            if (useBundledFfmpeg)
            {
                string extension = OperatingSystem.IsWindows() ? ".exe" : string.Empty;
                string bundledDirectory = Path.Combine(AppContext.BaseDirectory, "ffmpeg", "bin");
                FfmpegInstallation installation = await FfmpegTools.FindAsync();
                Check(installation.FfmpegPath == Path.Combine(bundledDirectory, "ffmpeg" + extension) &&
                    installation.FfprobePath == Path.Combine(bundledDirectory, "ffprobe" + extension),
                    "Automatic discovery uses packaged FFmpeg and ffprobe with no system PATH");
                ffmpegDirectory = bundledDirectory;
            }
            if (!string.IsNullOrWhiteSpace(ffmpegDirectory))
            {
                var directoryInput = Settings.FindControl<TextBox>("FfmpegDirectoryInput")!;
                string tempRoot = Path.GetDirectoryName(Projects.DirectoryPath)!;
                if ((Environment.GetEnvironmentVariable("PATH") ?? string.Empty).Split(Path.PathSeparator).Contains(ffmpegDirectory))
                    Check(await Settings.CheckFfmpegAsync(), "Automatic FFmpeg discovery on PATH");
                directoryInput.Text = Path.Combine(tempRoot, "missing-ffmpeg");
                Check(!await Settings.CheckFfmpegAsync(), "Missing FFmpeg reports a diagnostic in Settings");
                directoryInput.Text = ffmpegDirectory;
                Check(await Settings.CheckFfmpegAsync(), "Configured FFmpeg and ffprobe with libvorbis detected");
                if (useBundledFfmpeg)
                {
                    directoryInput.Text = string.Empty;
                    Check(await Settings.CheckFfmpegAsync(), "Bundled FFmpeg ready with the default Settings preference");
                }
                string? settingsScreenshot = Environment.GetEnvironmentVariable("VIC3_UI_TEST_SETTINGS_SCREENSHOT");
                if (!string.IsNullOrWhiteSpace(settingsScreenshot))
                {
                    await Task.Delay(150);
                    var size = new PixelSize((int)Math.Ceiling(Settings.Bounds.Width * RenderScaling),
                        (int)Math.Ceiling(Settings.Bounds.Height * RenderScaling));
                    using var bitmap = new RenderTargetBitmap(size, new Vector(96 * RenderScaling, 96 * RenderScaling));
                    bitmap.Render(Settings);
                    bitmap.Save(settingsScreenshot, PngBitmapEncoderOptions.Default);
                }
            }
            Check(Settings.HasChanges && Settings.SavePreferences(), "Manual settings save");
            Check(!config.AutoSaveIsEnabled && !config.AskForConversionConfirm && config.ModDefaultLanguage == GameLanguages.DefaultLanguages.French,
                "Settings values updated");
            if (useBundledFfmpeg)
                Check(string.IsNullOrEmpty(config.FfmpegDirectory), "Automatic bundled FFmpeg preference saved");
            else if (!string.IsNullOrWhiteSpace(ffmpegDirectory))
                Check(config.FfmpegDirectory == ffmpegDirectory, "FFmpeg directory saved in preferences");
            Check(await Settings.TryCloseAsync() && !Settings.IsVisible, "Settings overlay closes");

            string? conversionAudio = Environment.GetEnvironmentVariable("VIC3_UI_TEST_AUDIO_DIRECTORY");
            string? conversionCover = Environment.GetEnvironmentVariable("VIC3_UI_TEST_COVER_DIRECTORY");
            if (!string.IsNullOrWhiteSpace(ffmpegDirectory) && !string.IsNullOrWhiteSpace(conversionAudio) &&
                !string.IsNullOrWhiteSpace(conversionCover) && ModManager.CurrentMod is { Name: "RadioTapok" })
                await RunExportManagerSmokeAsync(useBundledFfmpeg ? string.Empty : ffmpegDirectory, conversionAudio, conversionCover);

            string? fmodAudio = Environment.GetEnvironmentVariable("VIC3_UI_TEST_FMOD_AUDIO");
            if (!string.IsNullOrWhiteSpace(fmodAudio))
            {
                var preview = new FmodPreviewWindow(config, fmodAudio);
                Task previewDialog = preview.ShowDialog(this);
                var play = preview.FindControl<Button>("PlayButton")!;
                var playback = preview.FindControl<TextBlock>("PlaybackStatus")!;
                for (int attempt = 0; !play.IsEnabled && attempt < 150; attempt++) await Task.Delay(100);
                string? gameStatus = preview.FindControl<TextBlock>("GameStatus")!.Text;
                Check(play.IsEnabled && gameStatus?.StartsWith("FMOD 2.02.") == true &&
                    gameStatus.Contains(VictoriaGameDiscovery.Validate(config.GameDirectory).FmodLibrary),
                    $"Automatically discovered game runtime: {gameStatus}");
                string gameRoot = config.GameDirectory;
                Check(preview.FindControl<TextBox>("AudioFile")!.Text == Path.GetFileName(fmodAudio),
                    "Preview shows the track filename even for a long source path");
                preview.FindControl<Slider>("VolumeInput")!.Value = 0;
                play.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                for (int attempt = 0; !playback.Text!.StartsWith("Playing") && attempt < 100; attempt++) await Task.Delay(50);
                Check(playback.Text!.StartsWith("Playing"), "FMOD plays the converted RadioTapok preview after a volume change");
                var progress = preview.FindControl<Slider>("Timeline")!;
                for (int attempt = 0; progress.Value == 0 && attempt < 100; attempt++) await Task.Delay(50);
                Check(progress.Value > 0, "FMOD playback position advances");
                preview.FindControl<Button>("PauseButton")!.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                for (int attempt = 0; !playback.Text!.StartsWith("Paused") && attempt < 100; attempt++) await Task.Delay(50);
                Check(playback.Text!.StartsWith("Paused"), "FMOD pause control");
                progress.Value = 20000;
                Check(preview.FindControl<TextBlock>("Elapsed")!.Text == "00:20", "FMOD slider seek control");
                play.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                for (int attempt = 0; progress.Value <= 20000 && attempt < 100; attempt++) await Task.Delay(50);
                Check(playback.Text!.StartsWith("Playing") && progress.Value > 20000, "FMOD resumes from the chosen position");
                preview.FindControl<Button>("StopButton")!.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                for (int attempt = 0; !playback.Text!.StartsWith("Stopped") && attempt < 100; attempt++) await Task.Delay(50);
                Check(playback.Text!.StartsWith("Stopped") && progress.Value == 0, "FMOD stop control");
                string? fmodScreenshot = Environment.GetEnvironmentVariable("VIC3_UI_TEST_FMOD_SCREENSHOT");
                if (!string.IsNullOrWhiteSpace(fmodScreenshot))
                {
                    await Task.Delay(150);
                    var size = new PixelSize((int)Math.Ceiling(preview.Bounds.Width * preview.RenderScaling),
                        (int)Math.Ceiling(preview.Bounds.Height * preview.RenderScaling));
                    using var bitmap = new RenderTargetBitmap(size, new Vector(96 * preview.RenderScaling, 96 * preview.RenderScaling));
                    bitmap.Render(preview);
                    bitmap.Save(fmodScreenshot, PngBitmapEncoderOptions.Default);
                }
                // Change only a link in the disposable test directory, leaving Steam's files intact.
                if (OperatingSystem.IsLinux())
                {
                    string manualRoot = Path.Combine(Path.GetDirectoryName(Projects.DirectoryPath)!, "manual game");
                    Directory.CreateDirectory(Path.Combine(manualRoot, "game"));
                    string binaries = Directory.CreateDirectory(Path.Combine(manualRoot, "binaries")).FullName;
                    File.CreateSymbolicLink(Path.Combine(binaries, "victoria3"), Path.Combine(gameRoot, "binaries", "victoria3"));
                    string library = Path.Combine(binaries, "libfmod.so");
                    File.CreateSymbolicLink(library + ".13", VictoriaGameDiscovery.Validate(gameRoot).FmodLibrary);
                    await preview.SelectGameDirectoryAsync(manualRoot);
                    Check(config.GameDirectory == manualRoot && playback.Text!.StartsWith("Stopped"),
                        "Manual game-root selection reconnects and remembers the installation");
                    File.Move(library + ".13", library);
                    play.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                    for (int attempt = 0; !playback.Text!.StartsWith("Playing") && attempt < 100; attempt++) await Task.Delay(50);
                    Check(playback.Text!.StartsWith("Playing") && preview.FindControl<TextBlock>("GameStatus")!.Text!.EndsWith(library),
                        "FMOD reloads the changed runtime path before playing again");
                }
                preview.Close();
                await previewDialog;
            }

            if (Environment.GetEnvironmentVariable("VIC3_UI_TEST_TUNING_PROJECT") is { Length: > 0 } tuningProject)
                await RunTuningSmokeAsync(tuningProject);

            var dialog = new CustomMessageBox("Smoke test", "Confirm the owner-modal window.", new DialogOption("OK", DialogChoice.Confirm, true));
            dialog.Opened += async (_, _) =>
            {
                await Task.Delay(200);
                dialog.Close(DialogChoice.Confirm);
            };
            Check(await dialog.ShowDialog<DialogChoice>(this) == DialogChoice.Confirm, "Owner-modal confirmation");

            Report("UI smoke test passed.");
            return 0;
        }
        catch (Exception exception)
        {
            Console.Error.WriteLine(exception);
            return 1;
        }
        finally
        {
            if (useBundledFfmpeg) Environment.SetEnvironmentVariable("PATH", originalSystemPath);
        }
    }

    private async Task RunExportManagerSmokeAsync(string ffmpegDirectory, string audioFixtures, string coverFixtures)
    {
        Navigate("Music Manager");
        Mod current = ModManager.CurrentMod!;
        string? audibleFixtures = Environment.GetEnvironmentVariable("VIC3_UI_TEST_EXPORT_AUDIO_DIRECTORY");
        string? fullSizeCovers = Environment.GetEnvironmentVariable("VIC3_UI_TEST_EXPORT_COVER_DIRECTORY");
        string mp3Path = string.IsNullOrWhiteSpace(audibleFixtures) ? Path.Combine(audioFixtures, "silence.mp3") :
            Path.Combine(audibleFixtures, "Test tone.mp3");
        string oggPath = string.IsNullOrWhiteSpace(audibleFixtures) ? Path.Combine(audioFixtures, "silence.ogg") :
            Path.Combine(audibleFixtures, "Test tone.ogg");
        string pngPath = Path.Combine(fullSizeCovers ?? coverFixtures, "cover.png");
        string jpegPath = Path.Combine(fullSizeCovers ?? coverFixtures, "cover.jpg");
        MusicAlbum mp3Album = musicManager.CreateAlbum("Vic3ModHelper test MP3");
        Song mp3 = (await musicManager.ImportTracksAsync([mp3Path])).Tracks.Single();
        IReadOnlyList<Song> additionalMedia = [];
        if (Environment.GetEnvironmentVariable("VIC3_UI_TEST_EXTENDED_MEDIA") == "1")
        {
            TrackImportResult media = await musicManager.ImportTracksAsync(
                [Path.Combine(audioFixtures, "tone.flac"), Path.Combine(audioFixtures, "with-audio.mp4"), Path.Combine(audioFixtures, "opus.ogg")]);
            Check(media.Tracks.Count == 3 && media.Failures.Count == 0 && media.Tracks.All(track => track.Duration > 0),
                "Import FLAC, MP4 audio and Ogg Opus using automatic bundled FFprobe");
            additionalMedia = media.Tracks;
        }
        int conversionCount = 1 + additionalMedia.Count;
        int totalTracks = 34 + conversionCount;
        musicManager.SetSelectedCover(pngPath);
        MusicAlbum oggAlbum = musicManager.CreateAlbum("Vic3ModHelper test OGG");
        Song ogg = (await musicManager.ImportTracksAsync([oggPath])).Tracks.Single();
        musicManager.SetSelectedCover(jpegPath);
        MusicTrackEditor.RenameTrack(current, mp3Album, mp3, "Vic3ModHelper converted test audio");
        MusicTrackEditor.RenameTrack(current, oggAlbum, ogg, "Vic3ModHelper OGG test audio");
        LocalizationEditor.SetTranslation(current, mp3.Title!.Key, "Russian", "Тестовая запись MP3");
        LocalizationEditor.SetTranslation(current, ogg.Title!.Key, "Russian", "Тестовая запись OGG");
        MarkLocalizationChanged("Added test track translations.");
        home.SetDraft(home.ReadDraft() with { Name = "RadioTapok Vic3ModHelper Test", Description = "Local cross-platform export verification.", Version = "1.5-test" });
        Navigate("Export");
        var path = exportPage.FindControl<TextBox>("ExportPathTextBox")!;
        var qualityInput = exportPage.FindControl<NumericUpDown>("VorbisQualityInput")!;
        var gainInput = exportPage.FindControl<NumericUpDown>("ConversionGainInput")!;
        Check(qualityInput.Value == 9m && gainInput.Value == -2m, "High-quality Vorbis export defaults");
        qualityInput.Value = 10m;
        gainInput.Value = -3m;
        var begin = exportPage.FindControl<Button>("BeginExportButton")!;
        var cancel = exportPage.FindControl<Button>("CancelExportButton")!;
        var status = exportPage.FindControl<TextBlock>("ExportStatus")!;
        var bar = exportPage.FindControl<ProgressBar>("ExportProgressBar")!;
        string parent = Environment.GetEnvironmentVariable("VIC3_UI_TEST_EXPORT_DIRECTORY") ?? Path.Combine(Path.GetDirectoryName(Projects.DirectoryPath)!, "export-workflow");
        path.Text = parent;
        await Task.Delay(100);
        string destination = ExportDestination.GetDirectory(parent, "RadioTapok Vic3ModHelper Test");
        Check(!Directory.Exists(destination) && begin.IsEnabled && exportPage.FindControl<SelectableTextBlock>("OutputPath")!.Text == destination,
            "Export path uses current project metadata draft");
        config.AskForConversionConfirm = true;
        config.FfmpegDirectory = Path.Combine(Path.GetDirectoryName(Projects.DirectoryPath)!, "missing-ffmpeg");

        begin.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        await CompleteDialogAsync(DialogChoice.Cancel);
        Check(status.Text == "Export canceled" && !Directory.Exists(destination) && begin.IsEnabled && !busy, "Cancel conversion confirmation restores export UI");

        begin.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        await CompleteDialogAsync(DialogChoice.SkipConversion);
        Check(exportPage.LastResult is { Tracks: 34, ConvertedAudioFiles: 0, ConvertedCovers: 2 } skippedResult && skippedResult.SkippedTracks == conversionCount && bar.Value == 100,
            "Skip audio conversion export succeeds without FFmpeg and reaches 100 percent");
        ModImportResult skipped = new ModImporter().Import(destination);
        Check(skipped.Warnings.Count == 0 && skipped.Project.MusicAlbums[3].Songs.Count == 0 && skipped.Project.MusicAlbums.Sum(album => album.Songs.Count) == 34,
            "Skipped export has no dangling references to tracks requiring conversion");

        begin.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        await CompleteDialogAsync(DialogChoice.Convert, waitForCompletion: false);
        await CompleteDialogAsync(DialogChoice.Confirm);
        Check(status.Text == "Export failed" && exportPage.LastResult is null && begin.IsEnabled && !busy &&
            new ModImporter().Import(destination).Project.MusicAlbums.Sum(album => album.Songs.Count) == 34,
            "Failed FFmpeg conversion preserves prior export and restores UI");

        config.FfmpegDirectory = ffmpegDirectory;
        begin.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        await CompleteDialogAsync(DialogChoice.Convert, waitForCompletion: false);
        await CompleteDialogAsync(DialogChoice.Cancel);
        Check(status.Text == "Export canceled" && new ModImporter().Import(destination).Project.MusicAlbums.Sum(album => album.Songs.Count) == 34,
            "Cancel replacement preserves prior export");

        begin.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        await CompleteDialogAsync(DialogChoice.Convert, waitForCompletion: false);
        await CompleteDialogAsync(DialogChoice.Confirm, waitForCompletion: false);
        for (int attempt = 0; attempt < 100 && !exportPage.FindControl<SelectableTextBlock>("ExportLogTextBlock")!.Text!.Contains("Exporting "); attempt++)
            await Task.Delay(20);
        Check(exportPage.IsExporting && cancel.IsEnabled && !ProjectChooser.IsEnabled && !SaveProjectButton.IsEnabled,
            "Active export allows cancellation while project actions are disabled");
        cancel.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        for (int attempt = 0; busy && attempt < 200; attempt++) await Task.Delay(50);
        Check(!busy && status.Text == "Export canceled" && begin.IsEnabled &&
            new ModImporter().Import(destination).Project.MusicAlbums.Sum(album => album.Songs.Count) == 34,
            "Cancel active replacement retains previous mod");

        begin.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        await CompleteDialogAsync(DialogChoice.ConvertDontAsk, waitForCompletion: false);
        await CompleteDialogAsync(DialogChoice.Confirm);
        Check(exportPage.LastResult is { Albums: 5, SkippedTracks: 0, ConvertedCovers: 2 } completedResult &&
            completedResult.Tracks == totalTracks && completedResult.ConvertedAudioFiles == conversionCount &&
            bar.Value == 100 && status.Text == "Export complete", "Repeated mixed-format export completed successfully");
        ModImportResult roundtrip = new ModImporter().Import(destination);
        Check(roundtrip.Warnings.Count == 0 && roundtrip.Project.Name == "RadioTapok Vic3ModHelper Test" &&
            roundtrip.Project.MusicAlbums.Sum(album => album.Songs.Count) == totalTracks && LocalizationEditor.GetLanguages(roundtrip.Project).Count == 2,
            "Completed mod reimports with all albums, tracks and languages");
        Song converted = roundtrip.Project.MusicAlbums[3].Songs.First();
        using (var vorbis = new NVorbis.VorbisReader(converted.OriginalPath!))
            Check(vorbis.TotalTime > TimeSpan.Zero && converted.Id == mp3.Id && converted.MusicPath == mp3.MusicPath &&
                converted.Title!.ToStringByLanguage("Russian") == "Тестовая запись MP3", "MP3 output is valid Vorbis with preserved identifiers and translations");
        foreach (Song source in additionalMedia)
        {
            Song exported = roundtrip.Project.MusicAlbums[3].Songs.Single(song => song.Id == source.Id);
            using var vorbis = new NVorbis.VorbisReader(exported.OriginalPath!);
            Check(vorbis.TotalTime > TimeSpan.Zero && exported.MusicPath == source.MusicPath,
                $"Converted {Path.GetExtension(source.OriginalPath)} source to game-ready Vorbis");
        }
        DdsCoverPixels png = DdsCoverDecoder.Read(roundtrip.Project.MusicAlbums[3].CoverImagePath);
        DdsCoverPixels jpeg = DdsCoverDecoder.Read(roundtrip.Project.MusicAlbums[4].CoverImagePath);
        using var pngSource = new Bitmap(pngPath);
        using var jpegSource = new Bitmap(jpegPath);
        Check(png.Width == pngSource.PixelSize.Width && png.Height == pngSource.PixelSize.Height && jpeg.Width == jpegSource.PixelSize.Width &&
            jpeg.Height == jpegSource.PixelSize.Height, "PNG and JPEG covers converted to readable DDS at their source dimensions");
        string? thumbnail = ModThumbnail.GetProjectPath(current);
        string? exportedThumbnail = ModThumbnail.GetProjectPath(roundtrip.Project);
        Check(thumbnail is not null && exportedThumbnail is not null &&
            exportedThumbnail == Path.Combine(destination, ".metadata", "thumbnail.png") &&
            File.ReadAllBytes(thumbnail).SequenceEqual(File.ReadAllBytes(exportedThumbnail)) &&
            File.ReadAllBytes(thumbnail).SequenceEqual(File.ReadAllBytes(Path.Combine(destination, "thumbnail.png"))),
            "Original mod thumbnail preserved for both launcher and Workshop in final export");
        Check(roundtrip.Project.MusicAlbums.Take(3).SelectMany(album => album.Songs).Select(song => song.Id)
            .SequenceEqual(current.MusicAlbums.Take(3).SelectMany(album => album.Songs).Select(song => song.Id)), "Original 33 track definitions retained in final export");
        Check(config.VorbisQuality == 10m && config.ConversionGainDb == -3m &&
            exportPage.FindControl<SelectableTextBlock>("ExportLogTextBlock")!.Text!.Contains("Vorbis quality 10, gain -3 dB"),
            "Export applies and remembers selected quality and gain");
        Check(!config.AskForConversionConfirm && config.ExportDirectory == Path.GetFullPath(parent) && HasUnsavedChanges &&
            ProjectChooser.IsEnabled && SaveProjectButton.IsEnabled && exportPage.FindControl<Button>("OpenOutputButton")!.IsEnabled,
            "Export remembers preferences and restores navigation without saving project edits");

        string? screenshot = Environment.GetEnvironmentVariable("VIC3_UI_TEST_EXPORT_SCREENSHOT");
        if (!string.IsNullOrWhiteSpace(screenshot))
        {
            await Task.Delay(150);
            var size = new PixelSize((int)Math.Ceiling(MainChrome.Bounds.Width * RenderScaling),
                (int)Math.Ceiling(MainChrome.Bounds.Height * RenderScaling));
            using var bitmap = new RenderTargetBitmap(size, new Vector(96 * RenderScaling, 96 * RenderScaling));
            bitmap.Render(MainChrome);
            bitmap.Save(screenshot, PngBitmapEncoderOptions.Default);
        }
        DiscardProjectChanges();
        Check(ModManager.CurrentMod?.Name == "RadioTapok" && ModManager.CurrentMod.MusicAlbums.Sum(album => album.Songs.Count) == 33,
            "Discard test edits restores original project after completed export");
    }

    private static void Check(bool condition, string description)
    {
        if (!condition) throw new InvalidOperationException($"Smoke test failed: {description}.");
        Console.WriteLine($"PASS: {description}");
    }

    private async Task TestVirtualizedTranslationsAsync()
    {
        var large = new Mod("Virtual rows", "", "1");
        var languages = new[] { "English", "Russian", "Spanish", "German", "Polish", "Japanese", "Korean", "French" };
        large.AdditionalLocalizationEntries = Enumerable.Range(0, 2000).Select(i =>
            new LocalizableTextEntry($"row_{i}") { Translations = languages.Select(l => new Translation(l, $"value {i}")).ToList() }).ToList();
        ActivateProject(large);
        Navigate("Localization Manager");
        await Task.Delay(150);
        var scroll = localizationManager.FindControl<ScrollViewer>("RowsScroll")!;
        var grid = localizationManager.FindControl<Grid>("TranslationGrid")!;
        Check(localizationManager.VisibleKeyCount == 2000 && grid.Children.Count < 600, "Limit editors to visible rows in a 16,000-cell table");
        TranslationInput("row_0", "English").Text = "edited";
        await Task.Delay(100);
        scroll.Offset = new Vector(0, scroll.Extent.Height);
        await Task.Delay(150);
        Check(TranslationInput("row_1999", "French").Text == "value 1999" && grid.Children.Count < 600,
            "Scroll to the last row without creating all editors");
        scroll.Offset = default;
        await Task.Delay(150);
        Check(TranslationInput("row_0", "English").Text == "edited", "Recreated rows reflect live edits");
        await SaveProjectAsync();
        Check(Projects.Load("Virtual_rows").AdditionalLocalizationEntries[0].ToStringByLanguage("English") == "edited",
            "Save an edited virtual row");
        Navigate("Home");
    }

    private TextBox TranslationInput(string key, string language) => localizationManager.FindControl<Grid>("TranslationGrid")!
        .Children.OfType<TextBox>().Single(input => input.Tag is ValueTuple<string, string> tuple && tuple == (key, language));

    private Button LanguageHeaderButton(string language, string action) => localizationManager.FindControl<Grid>("ColumnHeaders")!
        .Children.OfType<Border>().SelectMany(border => ((Grid)border.Child!).Children.OfType<Button>())
        .Single(button => Equals(button.Tag, language) && Equals(button.Content, action));

    private async Task CompleteLanguageDialogAsync(string name, string? duplicate = null)
    {
        for (int attempt = 0; attempt < 100; attempt++)
        {
            if (OwnedWindows.OfType<LanguageNameDialog>().FirstOrDefault(dialog => dialog.IsVisible) is { } dialog)
            {
                var selector = dialog.FindControl<ComboBox>("LanguageSelector")!;
                var custom = dialog.FindControl<TextBox>("CustomLanguageInput")!;
                var confirm = dialog.FindControl<Button>("ConfirmButton")!;
                void Choose(string value)
                {
                    GameLanguages.DefaultLanguages language = GameLanguages.ToDefaultLanguage(value);
                    selector.SelectedItem = ((IEnumerable<GameLanguageOption>)selector.ItemsSource!).First(option => option.Value == language);
                    if (language == GameLanguages.DefaultLanguages.Custom) custom.Text = value;
                }
                if (duplicate is not null)
                {
                    Choose(duplicate);
                    confirm.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                    Check(dialog.IsVisible && dialog.FindControl<TextBlock>("ValidationError")!.IsVisible, "Duplicate language rejected in dialog");
                }
                Choose(name);
                confirm.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                for (int wait = 0; busy && wait < 100; wait++) await Task.Delay(50);
                Check(!busy, "Language dialog operation completes");
                return;
            }
            await Task.Delay(50);
        }
        throw new InvalidOperationException("Expected language dialog did not open.");
    }

    private async Task CompleteDialogAsync(DialogChoice choice, bool waitForCompletion = true)
    {
        for (int attempt = 0; attempt < 100; attempt++)
        {
            if (OwnedWindows.OfType<CustomMessageBox>().FirstOrDefault(dialog => dialog.IsVisible) is { } dialog)
            {
                dialog.Close(choice);
                if (!waitForCompletion) return;
                for (int wait = 0; busy && wait < 200; wait++) await Task.Delay(50);
                Check(!busy, "Modal operation completes");
                return;
            }
            await Task.Delay(50);
        }
        throw new InvalidOperationException("Expected confirmation dialog did not open.");
    }
}
