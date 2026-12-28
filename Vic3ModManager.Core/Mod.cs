using System;
using System.Collections.Generic;
using Newtonsoft.Json.Linq;

namespace Vic3ModManager
{
    public sealed record ScriptExtension(bool Category, string? Owner, string? After, string Raw);

    /// <summary>
    /// Represents a mod.
    /// </summary>


    public class Mod
    {
        public const string MOD_STUCTURE_ITERATION = "5";

        /// <summary>
        /// Initializes a new instance of the <see cref="Mod"/> class.
        /// </summary>
        /// <param name="name">The name of the mod.</param>
        /// <param name="description">The description of the mod.</param>
        /// <param name="musicAlbums">The music albums of the mod.</param>
        /// <param name="version">The version of the mod.</param>
        
        public Mod(string name,
                   string description,
                   string version,
                   MusicAlbum[]? musicAlbums = null,
                   GameLanguages.DefaultLanguages? defaultLanguage = GameLanguages.DefaultLanguages.English)
        {
            Name = name ?? "untitled";
            Description = description ?? string.Empty;
            Version = version ?? "1.0";
            MusicAlbums = new List<MusicAlbum>(musicAlbums ?? []);
            DefaultLanguage = defaultLanguage ?? GameLanguages.DefaultLanguages.English;
        }

        public string ModStructureIteration { get; set; } = MOD_STUCTURE_ITERATION;

        public string Name { get; set; }
        public string Description { get; set; }
        public string Version { get; set; }
        public List<MusicAlbum> MusicAlbums { get; set; }
        public GameLanguages.DefaultLanguages DefaultLanguage { get; set; }
        // Optional fields extend iteration 5 while keeping older project files readable.
        public string? CustomDefaultLanguage { get; set; }
        [Newtonsoft.Json.JsonProperty(NullValueHandling = Newtonsoft.Json.NullValueHandling.Ignore)]
        public Audio.AudioDefaults? AudioDefaults { get; set; }
        public List<string> LocalizationLanguages { get; set; } = [];

        // Existing game mods may include metadata and resources that must survive re-export.
        public JObject? ImportedMetadata { get; set; }
        public string? SourceModDirectory { get; set; }
        public List<ScriptExtension> ScriptExtensions { get; set; } = [];
        public List<string> AdditionalFiles { get; set; } = [];
        public List<LocalizableTextEntry> AdditionalLocalizationEntries { get; set; } = [];

        public override string ToString()
        {
            return $"Name: {Name}, Description: {Description}, Version: {Version}, DefaultLanguage: {DefaultLanguage}";
        }
    }
}
