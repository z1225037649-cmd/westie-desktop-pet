using System;
using System.IO;
using System.Xml.Linq;
using WestiePet;

static class SettingsChecks
{
    static void Require(bool condition, string message)
    { if (!condition) throw new InvalidOperationException(message); }

    static int Main()
    {
        string path = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "小白.settings.xml"), temp = path + ".tmp";
        byte[] previous = File.Exists(path) ? File.ReadAllBytes(path) : null;
        byte[] previousTemp = File.Exists(temp) ? File.ReadAllBytes(temp) : null;
        try
        {
            Require(PetSettings.ClampSize(double.NaN) == PetSettings.DefaultSize, "NaN size must use the default.");
            Require(PetSettings.ClampSize(double.PositiveInfinity) == PetSettings.DefaultSize, "Infinite size must use the default.");
            Require(PetSettings.ClampSize(-9) == PetSettings.MinimumSize, "Small sizes must be clamped.");
            Require(PetSettings.ClampSize(9) == PetSettings.MaximumSize, "Large sizes must be clamped.");
            Require(PetSettings.ReadNumber("NaN", 12) == 12, "NaN coordinates must use the safe fallback.");
            Require(PetSettings.ReadNumber("Infinity", 12) == 12, "Infinite coordinates must use the safe fallback.");
            Require(PetSettings.ReadNumber("12.5", 0) == 12.5, "Invariant-culture decimal values must load.");
            Require(PetSettings.ReadCount("-4") == 0 && PetSettings.ReadCount("invalid") == 0, "Invalid counts must reset safely.");
            Require(PetSettings.ReadCount("42") == 42, "Stored interaction counts must load.");
            Require(PetSettings.ReadName("   ") == "小白", "Empty names must fall back to the legacy default.");
            Require(PetSettings.ReadName("  小白朋友  ") == "小白朋友", "Names must be trimmed.");
            Require(PetSettings.ReadName("abcdefghijklmn").Length == 12, "Names must respect the display limit.");
            ProfileDefaultsAreBreedSpecific();
            LegacyVersionOneSettingsMigrateToActiveBreed(path);
            LegacyProfilesSurviveSwitchSaveReload(path);
            ProfilesRoundTripIndependently(path);
            UnicodeNamesRemainSerializable(path);
            Console.WriteLine("PASS: legacy and profile settings, independent pet identities, safe values and global preferences.");
            return 0;
        }
        catch (Exception error) { Console.WriteLine("FAIL: " + error); return 1; }
        finally { Restore(path, previous); Restore(temp, previousTemp); }
    }

    static void ProfileDefaultsAreBreedSpecific()
    {
        PetSettings defaults = new PetSettings();
        Require(defaults.Westie.Name == "小白" && defaults.Westie.Affection == 0 && defaults.Westie.Treats == 0,
            "Westie must start with its own default identity and empty counts.");
        Require(defaults.Corgi.Name == "橘子" && defaults.Corgi.Affection == 0 && defaults.Corgi.Treats == 0,
            "Corgi must start with its own default identity and empty counts.");
    }

    static void LegacyVersionOneSettingsMigrateToActiveBreed(string path)
    {
        new XElement("westie", new XAttribute("version", 1),
            new XElement("left", "123"), new XElement("top", "234"), new XElement("size", "0.57"),
            new XElement("roam", "false"), new XElement("topmost", "false"), new XElement("autoHideFullscreen", "false"),
            new XElement("breed", "corgi"), new XElement("name", "原来的小白"),
            new XElement("affection", "27"), new XElement("treats", "15")).Save(path);
        PetSettings migrated = PetSettings.Load();
        Require(migrated.Breed == "corgi" && migrated.Corgi.Name == "原来的小白"
            && migrated.Corgi.Affection == 27 && migrated.Corgi.Treats == 15,
            "Version-1 values must migrate to the selected Corgi without loss.");
        Require(migrated.Westie.Name == "小白" && migrated.Westie.Affection == 0 && migrated.Westie.Treats == 0,
            "The non-selected Westie must start as a separate profile, not inherit Corgi history.");
        Require(migrated.Left == 123 && migrated.Top == 234 && migrated.Size == .57
            && !migrated.Roam && !migrated.Topmost && !migrated.AutoHideFullscreen,
            "Legacy global window preferences must survive identity migration.");

        new XElement("westie", new XAttribute("version", 1), new XElement("breed", "westie"),
            new XElement("name", "西高地伙伴"), new XElement("affection", "4"), new XElement("treats", "6")).Save(path);
        PetSettings oldWestie = PetSettings.Load();
        Require(oldWestie.Westie.Name == "西高地伙伴" && oldWestie.Westie.Affection == 4 && oldWestie.Westie.Treats == 6
            && oldWestie.Corgi.Name == "橘子" && oldWestie.Corgi.Affection == 0 && oldWestie.Corgi.Treats == 0,
            "Version-1 Westie data must migrate to Westie only.");

        new XElement("westie", new XAttribute("version", 1), new XElement("breed", "unknown"),
            new XElement("affection", "-4"), new XElement("treats", "invalid")).Save(path);
        PetSettings invalidLegacy = PetSettings.Load();
        Require(invalidLegacy.Breed == "westie" && invalidLegacy.Westie.Name == "小白"
            && invalidLegacy.Westie.Affection == 0 && invalidLegacy.Westie.Treats == 0,
            "Unknown legacy breeds and invalid data must fall back safely.");
    }

    static void LegacyProfilesSurviveSwitchSaveReload(string path)
    {
        foreach (string legacyBreed in new[] { "westie", "corgi", null })
        {
            string originalBreed = legacyBreed ?? "westie";
            string otherBreed = originalBreed == "corgi" ? "westie" : "corgi";
            string originalName = legacyBreed == null ? "早期伙伴" : originalBreed == "corgi" ? "旧柯基" : "旧西高地";
            string otherName = otherBreed == "corgi" ? "橘子" : "小白";
            string scenario = legacyBreed == null ? "Legacy settings without a breed" : "Version-1 " + legacyBreed;
            new XElement("westie", new XAttribute("version", 1),
                new XElement("left", "-321"), new XElement("top", "234"), new XElement("size", "0.57"),
                new XElement("roam", "false"), new XElement("topmost", "false"), new XElement("autoHideFullscreen", "false"),
                legacyBreed == null ? null : new XElement("breed", legacyBreed),
                new XElement("name", originalName), new XElement("affection", "27"), new XElement("treats", "15")).Save(path);
            PetSettings migrated = PetSettings.Load();
            Require(migrated.Breed == originalBreed && migrated.Name == originalName
                && migrated.Affection == 27 && migrated.Treats == 15,
                scenario + ": migration must initially select the original dog and retain its history.");

            foreach (string selectedBreed in new[] { otherBreed, originalBreed })
            {
                migrated.Breed = selectedBreed;
                migrated.Save();
                migrated = PetSettings.Load();
                PetProfileSettings original = originalBreed == "corgi" ? migrated.Corgi : migrated.Westie;
                PetProfileSettings other = otherBreed == "corgi" ? migrated.Corgi : migrated.Westie;
                string step = scenario + " after switching to " + selectedBreed + " and saving/reloading";
                Require(original.Name == originalName && original.Affection == 27 && original.Treats == 15,
                    step + ": the original dog's identity and history must survive even while inactive.");
                Require(other.Name == otherName && other.Affection == 0 && other.Treats == 0,
                    step + ": the other dog must retain its own defaults without inheriting history.");
                bool originalSelected = selectedBreed == originalBreed;
                Require(migrated.Breed == selectedBreed && migrated.Name == (originalSelected ? originalName : otherName)
                    && migrated.Affection == (originalSelected ? 27 : 0) && migrated.Treats == (originalSelected ? 15 : 0),
                    step + ": the saved selection and active accessors must agree with the selected profile.");
                Require(migrated.Left == -321 && migrated.Top == 234 && migrated.Size == .57
                    && !migrated.Roam && !migrated.Topmost && !migrated.AutoHideFullscreen,
                    step + ": all shared window preferences must survive migration and persistence.");
                XElement saved = XElement.Load(path);
                Require((string)saved.Attribute("version") == "2" && saved.Element("pets") != null
                    && saved.Element("name") == null && saved.Element("affection") == null && saved.Element("treats") == null,
                    step + ": migrated data must be saved in the per-pet schema.");
            }
        }
    }

    static void ProfilesRoundTripIndependently(string path)
    {
        PetSettings stored = new PetSettings { Breed = "westie", Left = -240, Top = 90, Size = .73,
            Roam = false, Topmost = false, AutoHideFullscreen = false };
        stored.Westie.Name = "雪团"; stored.Westie.Affection = 18; stored.Westie.Treats = 2;
        stored.Corgi.Name = "橘子朋友"; stored.Corgi.Affection = 5; stored.Corgi.Treats = 13;
        stored.Save();
        PetSettings loaded = PetSettings.Load();
        Require(loaded.Westie.Name == "雪团" && loaded.Westie.Affection == 18 && loaded.Westie.Treats == 2,
            "Westie profile values must roundtrip.");
        Require(loaded.Corgi.Name == "橘子朋友" && loaded.Corgi.Affection == 5 && loaded.Corgi.Treats == 13,
            "Corgi profile values must roundtrip independently.");
        loaded.Breed = "corgi";
        Require(loaded.Name == "橘子朋友" && loaded.Affection == 5 && loaded.Treats == 13,
            "Active compatibility accessors must follow the selected pet.");
        Require(loaded.Left == -240 && loaded.Top == 90 && loaded.Size == .73
            && !loaded.Roam && !loaded.Topmost && !loaded.AutoHideFullscreen,
            "Version-2 settings must retain shared window preferences.");
        XElement saved = XElement.Load(path);
        Require((string)saved.Attribute("version") == "2" && saved.Element("pets") != null
            && saved.Element("name") == null && saved.Element("affection") == null,
            "Save must write the version-2 per-pet schema rather than the old shared identity fields.");

        new XElement("westie", new XAttribute("version", 2), new XElement("breed", "corgi"),
            new XElement("pets", new XElement("pet", new XAttribute("breed", "corgi"),
                new XElement("name", "   "), new XElement("affection", "-3"), new XElement("treats", "not-a-number")))).Save(path);
        PetSettings repaired = PetSettings.Load();
        Require(repaired.Corgi.Name == "橘子" && repaired.Corgi.Affection == 0 && repaired.Corgi.Treats == 0
            && repaired.Westie.Name == "小白" && repaired.Westie.Affection == 0,
            "Missing or invalid profile values must use breed-specific safe defaults.");
    }

    static void UnicodeNamesRemainSerializable(string path)
    {
        string prefix = new string('\u7532', 11), emoji = "\ud83d\udc36";
        Require(PetSettings.ReadName(prefix + emoji) == prefix,
            "A length-limited name must not retain half of a surrogate pair.");
        string fits = new string('\u7532', 10) + emoji;
        Require(PetSettings.ReadName(fits) == fits, "A complete emoji fitting the length limit must be preserved.");
        foreach (bool legacy in new[] { true, false })
        {
            XElement profile = new XElement("pet", new XAttribute("breed", "corgi"),
                new XElement("name", prefix + emoji), new XElement("affection", "17"), new XElement("treats", "8"));
            new XElement("westie", new XAttribute("version", legacy ? 1 : 2), new XElement("breed", "corgi"),
                legacy ? (object)profile.Elements() : new XElement("pets", profile)).Save(path);
            PetSettings loaded = PetSettings.Load();
            Require(loaded.Corgi.Name == prefix && loaded.Corgi.Affection == 17 && loaded.Corgi.Treats == 8,
                "Loading a valid long Unicode name must preserve the profile and valid XML characters.");
            loaded.Save();
            PetSettings reloaded = PetSettings.Load();
            Require(reloaded.Corgi.Name == prefix && reloaded.Corgi.Affection == 17 && reloaded.Corgi.Treats == 8,
                "A shortened Unicode name must remain serializable and survive save/reload.");
            loaded.Corgi.Name = fits; loaded.Save();
            Require(PetSettings.Load().Corgi.Name == fits, "Complete surrogate pairs must survive save/reload.");
        }
    }

    static void Restore(string path, byte[] data)
    {
        if (data == null) { if (File.Exists(path)) File.Delete(path); }
        else File.WriteAllBytes(path, data);
    }
}
