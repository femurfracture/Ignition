// Every graphics option of larp's settings file (data\<title id>\settings.ini, read when the game starts), as larp's
// own list has them (crates/larp-game/src/settings.rs: its [picture] options, which larp knows work, and its [untested]
// ones, the game's own settings larp passes on without knowing what each changes), grouped as Darner's are in Settings >
// Graphics; and an auto-detect that picks them for this PC, as Darner's "rig --apply" does for Darner. A key larp's build
// doesn't know, or a value it doesn't take, larp reports in its log and leaves out.
using System;
using System.Collections.Generic;
using System.Linq;
using Microsoft.Win32;

namespace Ignition
{
    static class LarpSettings
    {
        public sealed class Option
        {
            public readonly string Section, Key, Group, Caption;
            public readonly string[] Values;
            public Option(string section, string key, string group, string caption, string[] values)
            { Section = section; Key = key; Group = group; Caption = caption; Values = values; }
            public bool IsQuality => Values.Length == 4 && Values[0] == "low" && Values[3] == "ultra";
            public bool IsSwitch => Values.Length == 2 && Values[0] == "off" && Values[1] == "on";
        }

        // VODKA 0.7.x, larp-game/src/settings.rs: the output sizes it accepts at launch.
        public static readonly string[] VodkaResolutions =
        {
            "3840x2400", "3840x2160", "3440x1440", "2560x1600", "2560x1440", "1920x1200",
            "1920x1080", "1680x1050", "1664x936", "1280x800", "1280x720",
        };

        /// <summary>Every option, in the order Settings shows them; Group is one of <see cref="Groups"/>.</summary>
        public static readonly Option[] Options =
        {
            new Option("picture", "resolution", "picture", "RESOLUTION", new[] { "3840x2160", "5120x1440", "3440x1440", "2560x1440", "1920x1080", "1664x936", "1280x720" }),
            new Option("picture", "upscaler", "picture", "UPSCALER", new[] { "off", "dlss", "fsr", "dittosr" }),
            new Option("picture", "upscaler_mode", "picture", "UPSCALER MODE", new[] { "native", "ultra quality", "quality", "balanced", "performance", "ultra performance" }),
            new Option("picture", "upscaler_sharpening", "picture", "SHARPENING", new[] { "off", "0.1", "0.2", "0.3", "0.4", "0.5", "0.6", "0.7", "0.8", "0.9", "1" }),
            new Option("picture", "scaling_mode", "picture", "GAME'S RENDER SCALE", new[] { "1/1", "1/2", "2/3", "3/4", "4/5", "5/6", "7/8", "9/10", "11/12", "14/15", "29/30" }),
            new Option("picture", "taa", "picture", "TEMPORAL ANTI-ALIASING", new[] { "0", "1", "2" }),
            new Option("picture", "exposure", "picture", "EXPOSURE (EV)", new[] { "-2.0", "-1.5", "-1.0", "-0.75", "-0.5", "-0.25", "0.0", "+0.25", "+0.5", "+0.75", "+1.0", "+1.5", "+2.0" }),
            new Option("picture", "gamma", "picture", "GAMMA", new[] { "0", "1", "2", "3", "4", "5", "6", "7", "8", "9", "10", "11", "12", "13", "14", "15", "16", "17", "18", "19", "20", "21", "22", "23", "24", "25", "26", "27", "28", "29", "30" }),
            new Option("picture", "sync_interval", "picture", "SYNC INTERVAL", new[] { "1", "2", "3", "4" }),
            new Option("picture", "frame_generation", "framegen", "FRAME GENERATION", new[] { "off", "2x", "3x", "4x", "5x", "6x" }),
            new Option("picture", "frame_generator", "framegen", "FRAME GENERATOR", new[] { "dlss", "fsr", "mvfg", "ditto" }),
            new Option("picture", "reflex", "framegen", "NVIDIA REFLEX", new[] { "off", "on", "boost" }),
            new Option("untested", "object_detail_distance", "distance", "RENDER DISTANCE", new[] { "0.25", "0.5", "0.75", "1", "1.5", "2", "4" }),
            new Option("untested", "grass_lod", "distance", "GRASS DISTANCE", new[] { "0.25", "0.5", "0.75", "1", "1.5", "2", "4" }),
            new Option("untested", "small_cull_threshold", "distance", "SMALL OBJECT CULL SIZE", new[] { "0", "0.5", "1", "2", "4" }),
            new Option("untested", "imposter_quality", "distance", "IMPOSTER QUALITY", new[] { "low", "medium", "high", "ultra" }),
            new Option("untested", "vehicle_lod_bias", "distance", "VEHICLE DETAIL BIAS", new[] { "-1", "-0.5", "0", "0.5", "1" }),
            new Option("untested", "vehicle_hd_count", "distance", "HIGH-DETAIL VEHICLES", new[] { "0", "1", "2", "3", "4", "6", "8" }),
            new Option("untested", "graphics_quality_preset", "quality", "GRAPHICS QUALITY PRESET", new[] { "0", "1", "2", "3" }),
            new Option("untested", "lighting_quality", "quality", "LIGHTING", new[] { "low", "medium", "high", "ultra" }),
            new Option("untested", "global_illumination_quality", "quality", "GLOBAL ILLUMINATION", new[] { "low", "medium", "high", "ultra" }),
            new Option("untested", "particle_quality", "quality", "PARTICLES", new[] { "low", "medium", "high", "ultra" }),
            new Option("untested", "subsurface_scatter_quality", "quality", "SUBSURFACE SCATTERING", new[] { "low", "medium", "high", "ultra" }),
            new Option("untested", "tessellation", "quality", "TESSELLATION", new[] { "low", "medium", "high", "ultra" }),
            new Option("untested", "alpha_transmission", "quality", "LIGHT THROUGH THIN SURFACES", new[] { "low", "medium", "high", "ultra" }),
            new Option("untested", "decal_quality", "quality", "DECAL QUALITY", new[] { "low", "medium", "high", "ultra" }),
            new Option("untested", "deepsurface_quality", "quality", "DEEP SURFACE QUALITY", new[] { "low", "medium", "high", "ultra" }),
            new Option("untested", "fur_display_quality", "quality", "FUR DISPLAY QUALITY", new[] { "low", "medium", "high", "ultra" }),
            new Option("untested", "hair_simulation_quality", "quality", "HAIR SIMULATION QUALITY", new[] { "low", "medium", "high", "ultra" }),
            new Option("untested", "hair_gpu_memory_budget", "quality", "HAIR MEMORY BUDGET", new[] { "low", "medium", "high", "ultra" }),
            new Option("untested", "pom_quality", "quality", "PARALLAX OCCLUSION QUALITY", new[] { "low", "medium", "high", "ultra" }),
            new Option("untested", "tree_quality", "quality", "TREE QUALITY", new[] { "low", "medium", "high", "ultra" }),
            new Option("untested", "tree_tessellation_enabled", "quality", "TREE TESSELLATION", new[] { "off", "on" }),
            new Option("untested", "damage_models_enabled", "quality", "DAMAGE MODELS", new[] { "off", "on" }),
            new Option("untested", "timecycle_quality", "quality", "TIME-OF-DAY QUALITY", new[] { "low", "medium", "high", "ultra" }),
            new Option("untested", "lens_flares_screen_res_div_exponent", "quality", "LENS FLARE RESOLUTION SHIFT", new[] { "0", "1", "2", "3", "4" }),
            new Option("untested", "ssro_sample_count", "quality", "SCREEN-SPACE SAMPLES", new[] { "1", "2", "4", "8" }),
            new Option("untested", "sharpen_intensity", "quality", "SHARPENING STRENGTH (ADV.)", new[] { "0", "0.25", "0.5", "0.75", "1", "1.25", "1.5", "2" }),
            new Option("untested", "map_msaa", "quality", "MAP MULTISAMPLING", new[] { "off", "on" }),
            new Option("untested", "vrs_enabled", "quality", "VARIABLE-RATE SHADING", new[] { "off", "on" }),
            new Option("untested", "desired_fps", "quality", "DESIRED FRAME RATE", new[] { "30", "40", "60" }),
            new Option("untested", "directional_shadow_quality", "shadows", "SUN SHADOWS", new[] { "low", "medium", "high", "ultra" }),
            new Option("untested", "local_shadow_quality", "shadows", "LIGHT SHADOWS", new[] { "low", "medium", "high", "ultra" }),
            new Option("untested", "directional_screen_space_shadow_quality", "shadows", "SUN SCREEN-SPACE SHADOWS", new[] { "0", "1", "2", "3" }),
            new Option("untested", "shadow_soft_shadows", "shadows", "SOFT SHADOWS", new[] { "low", "medium", "high", "ultra" }),
            new Option("untested", "shadow_long_shadows", "shadows", "LONG SHADOWS", new[] { "off", "on" }),
            new Option("untested", "shadow_particle_shadows", "shadows", "PARTICLE SHADOWS", new[] { "off", "on" }),
            new Option("untested", "shadow_grass_shadows", "shadows", "GRASS SHADOWS", new[] { "low", "medium", "high", "ultra" }),
            new Option("untested", "shadow_alpha_shadow_quality", "shadows", "SEE-THROUGH SHADOW QUALITY", new[] { "low", "medium", "high", "ultra" }),
            new Option("untested", "shadow_alpha_tinted_shadows", "shadows", "TINTED SEE-THROUGH SHADOWS", new[] { "off", "on" }),
            new Option("untested", "world_height_shadow_quality", "shadows", "HEIGHT-MAP SHADOW QUALITY", new[] { "0", "1", "2", "3" }),
            new Option("untested", "bvh_quality", "shadows", "RAY TRACING", new[] { "low", "medium", "high", "ultra" }),
            new Option("untested", "rt_directional_shadows", "shadows", "RAY-TRACED SUN SHADOWS", new[] { "low", "medium", "high", "ultra" }),
            new Option("untested", "rt_local_shadows", "shadows", "RAY-TRACED LOCAL SHADOWS", new[] { "low", "medium", "high", "ultra" }),
            new Option("untested", "rt_dynamic_shadows", "shadows", "RAY-TRACED MOVING SHADOWS", new[] { "off", "on" }),
            new Option("untested", "rt_lod_light_shadows", "shadows", "RAY-TRACED DISTANT LIGHTS", new[] { "off", "on" }),
            new Option("untested", "reflection_quality", "reflections", "REFLECTIONS", new[] { "low", "medium", "high", "ultra" }),
            new Option("untested", "mirror_quality", "reflections", "MIRROR QUALITY", new[] { "low", "medium", "high", "ultra" }),
            new Option("untested", "water_reflection_ssr", "reflections", "WATER REFLECTIONS", new[] { "off", "on" }),
            new Option("untested", "water_reflection_res_x", "reflections", "WATER REFLECTION WIDTH", new[] { "256", "512", "1024", "2048" }),
            new Option("untested", "water_reflection_res_y", "reflections", "WATER REFLECTION HEIGHT", new[] { "128", "256", "512", "1024" }),
            new Option("untested", "water_quality", "water", "WATER", new[] { "low", "medium", "high", "ultra" }),
            new Option("untested", "water_lighting_quality", "water", "WATER LIGHTING QUALITY", new[] { "low", "medium", "high", "ultra" }),
            new Option("untested", "water_simulation_quality", "water", "WATER SIMULATION QUALITY", new[] { "low", "medium", "high", "ultra" }),
            new Option("untested", "water_surface_wave_sim_quality", "water", "WATER WAVE SIMULATION", new[] { "low", "medium", "high", "ultra" }),
            new Option("untested", "water_tessellation_quality", "water", "WATER TESSELLATION", new[] { "low", "medium", "high", "ultra" }),
            new Option("untested", "volumetrics_quality", "water", "FOG AND LIGHT SHAFTS", new[] { "low", "medium", "high", "ultra" }),
            new Option("untested", "volumetrics_lighting_quality", "water", "VOLUMETRIC LIGHTING QUALITY", new[] { "low", "medium", "high", "ultra" }),
            new Option("untested", "volumetrics_raymarch_resolution_unclamped", "water", "VOLUMETRIC FULL RESOLUTION", new[] { "off", "on" }),
            new Option("picture", "motion_blur", "effects", "MOTION BLUR", new[] { "off", "on" }),
            new Option("picture", "motion_blur_limit", "effects", "MOTION BLUR LIMIT", new[] { "4", "8", "12", "16", "24", "32" }),
            new Option("picture", "motion_blur_scale", "effects", "MOTION BLUR SCALE", new[] { "0.25", "0.5", "0.75", "1", "1.5", "2" }),
            new Option("picture", "texture_detail", "textures", "TEXTURE DETAIL", new[] { "full", "1 level down", "2 levels down" }),
            new Option("untested", "texture_quality", "textures", "TEXTURE QUALITY", new[] { "low", "medium", "high", "ultra" }),
            new Option("untested", "texture_streaming_quality", "textures", "TEXTURE STREAMING QUALITY", new[] { "low", "medium", "high", "ultra" }),
            new Option("untested", "texture_level_bias", "textures", "TEXTURE LEVEL BIAS", new[] { "-2", "-1", "-0.5", "0", "0.5", "1" }),
            new Option("untested", "decoration_texture_shift", "textures", "DECORATION TEXTURE SHIFT", new[] { "0", "1", "2", "3" }),
            new Option("untested", "people_texture_limit", "textures", "PEOPLE TEXTURE LIMIT", new[] { "low", "medium", "high", "ultra" }),
            new Option("untested", "people_props_texture_limit", "textures", "PEOPLE PROPS TEXTURE LIMIT", new[] { "low", "medium", "high", "ultra" }),
            new Option("untested", "vehicle_texture_limit", "textures", "VEHICLE TEXTURE LIMIT", new[] { "low", "medium", "high", "ultra" }),
            new Option("untested", "weapon_texture_limit", "textures", "WEAPON TEXTURE LIMIT", new[] { "low", "medium", "high", "ultra" }),
            new Option("untested", "texture_distance_all", "textures", "TEXTURE DISTANCE, ALL", new[] { "0.25", "0.5", "0.75", "1", "1.5", "2", "4" }),
            new Option("untested", "texture_distance_high_mat", "textures", "TEXTURE DISTANCE, HIGH MAT.", new[] { "0.0625", "0.125", "0.1875", "0.25", "0.375", "0.5", "1" }),
            new Option("untested", "texture_distance_medium_mat", "textures", "TEXTURE DISTANCE, MEDIUM MAT.", new[] { "0.125", "0.25", "0.375", "0.5", "0.75", "1", "2" }),
            new Option("untested", "texture_distance_low_mat", "textures", "TEXTURE DISTANCE, LOW MAT.", new[] { "0.25", "0.5", "0.75", "1", "1.5", "2", "4" }),
            new Option("untested", "texture_distance_buildings", "textures", "TEXTURE DISTANCE, BUILDINGS", new[] { "0.25", "0.5", "0.75", "1", "1.5", "2", "4" }),
            new Option("untested", "texture_distance_objects", "textures", "TEXTURE DISTANCE, OBJECTS", new[] { "0.25", "0.5", "0.75", "1", "1.5", "2", "4" }),
            new Option("untested", "texture_distance_hd_models", "textures", "TEXTURE DISTANCE, HD MODELS", new[] { "0.25", "0.5", "0.75", "1", "1.5", "2", "4" }),
            new Option("untested", "texture_distance_lone_hd", "textures", "TEXTURE DISTANCE, LONE HD", new[] { "0.25", "0.5", "0.75", "1", "1.5", "2", "4" }),
            new Option("untested", "texture_distance_distant", "textures", "TEXTURE DISTANCE, DISTANT", new[] { "0.5", "1", "1.5", "2", "3", "4", "8" }),
            new Option("untested", "texture_distance_far_1", "textures", "TEXTURE DISTANCE, FAR 1", new[] { "1", "2", "3", "4", "6", "8", "16" }),
            new Option("untested", "texture_distance_far_2", "textures", "TEXTURE DISTANCE, FAR 2", new[] { "2", "4", "6", "8", "12", "16", "32" }),
            new Option("untested", "texture_distance_far_3", "textures", "TEXTURE DISTANCE, FAR 3", new[] { "4", "8", "12", "16", "24", "32", "64" }),
            new Option("untested", "texture_distance_far_4", "textures", "TEXTURE DISTANCE, FAR 4", new[] { "8", "16", "24", "32", "48", "64", "128" }),
            new Option("untested", "texture_upgrades_a_frame", "textures", "TEXTURE UPGRADES A FRAME", new[] { "1", "2", "5", "10", "20", "40" }),
            new Option("picture", "nvapi_cvv", "memory", "CPU-VISIBLE VIDEO MEMORY", new[] { "off", "on" }),
            new Option("untested", "async_compute_enabled", "memory", "ASYNCHRONOUS COMPUTE", new[] { "off", "on" }),
            new Option("untested", "transfer_queues_enabled", "memory", "TRANSFER QUEUES", new[] { "off", "on" }),
            new Option("picture", "hud_placement", "display", "HUD PLACEMENT", new[] { "centered", "screen edges" }),
            new Option("picture", "hud_scale", "display", "HUD SCALE", new[] { "50%", "75%", "100%", "125%", "150%" }),
            new Option("picture", "first_person", "display", "FIRST-PERSON VIEW", new[] { "off", "on" }),
        };

        /// <summary>Keys larp 1.2.4 renamed (crates/larp-game/src/settings.rs RENAMED_KEYS): the current key and the old
        /// one, which a settings file made by an older larp still has. larp reads either.</summary>
        public static readonly Dictionary<string, string> OldKeys = new Dictionary<string, string>
        {
            ["object_detail_distance"] = "lod_scale",
            ["texture_distance_all"] = "tex_lod_scale_global",
            ["texture_distance_high_mat"] = "tex_lod_scale_mat_high",
            ["texture_distance_medium_mat"] = "tex_lod_scale_mat_med",
            ["texture_distance_low_mat"] = "tex_lod_scale_mat_low",
            ["texture_distance_buildings"] = "tex_lod_scale_buildings",
            ["texture_distance_objects"] = "tex_lod_scale_objects",
            ["texture_distance_hd_models"] = "tex_lod_scale_hd",
            ["texture_distance_lone_hd"] = "tex_lod_scale_orphan_hd",
            ["texture_distance_distant"] = "tex_lod_scale_lod",
            ["texture_distance_far_1"] = "tex_lod_scale_slod1",
            ["texture_distance_far_2"] = "tex_lod_scale_slod2",
            ["texture_distance_far_3"] = "tex_lod_scale_slod3",
            ["texture_distance_far_4"] = "tex_lod_scale_slod4",
            ["texture_upgrades_a_frame"] = "max_tex_upgrades_per_frame",
            ["decoration_texture_shift"] = "decoration_resolution_shift",
            ["texture_level_bias"] = "manual_mip_bias",
            ["people_texture_limit"] = "ped_max_texture_quality",
            ["people_props_texture_limit"] = "ped_prop_max_texture_quality",
            ["vehicle_texture_limit"] = "vehicle_max_texture_quality",
            ["weapon_texture_limit"] = "weapon_max_texture_quality",
        };

        /// <summary>What Default gives for larp's own options (larp's Target::layer_default) and for the game's options
        /// whose own value larp names; the rest leave the game's own, which larp doesn't know.</summary>
        public static readonly Dictionary<string, string> DefaultValue = new Dictionary<string, string>
        {
            ["upscaler_mode"] = "performance", ["upscaler_sharpening"] = "off", ["frame_generation"] = "off", ["reflex"] = "on",
            ["texture_detail"] = "full", ["exposure"] = "0.0", ["hud_placement"] = "centered", ["hud_scale"] = "100%",
            ["nvapi_cvv"] = "off", ["first_person"] = "off", ["motion_blur_limit"] = "16", ["motion_blur_scale"] = "1", ["gamma"] = "15",
        };

        /// <summary>What an option does, in a line, from larp's own description of it (its "about"); none where the
        /// caption says it all.</summary>
        public static readonly Dictionary<string, string> About = new Dictionary<string, string>
        {
            ["resolution"] = "The size of the game's window and picture. Read once, when the game starts.",
            ["upscaler_mode"] = "How small the game renders before the upscaler fills the screen: lower modes give more frames and a softer picture. Native renders at full size and only smooths edges.",
            ["upscaler_sharpening"] = "Sharpens the upscaled picture: FSR's own sharpening under FSR, NVIDIA Image Scaling under DLSS. DittoSR sharpens by its own dittosr.ini.",
            ["scaling_mode"] = "The game's own render size, as a part of the screen. Only used while no larp upscaler runs.",
            ["taa"] = "The game's own anti-aliasing: 0 is off. Leave it at Default with an upscaler, which smooths edges itself.",
            ["exposure"] = "Makes the finished picture brighter or darker, in steps of light (EV). Changes at once.",
            ["gamma"] = "The picture's gamma. The game's own is 15, which is gamma 2.4.",
            ["sync_interval"] = "How many screen refreshes each frame waits for: 2 on a 60 Hz screen is 30 frames a second. It only limits the frame rate while the game has no frame rate cap.",
            ["frame_generation"] = "How many pictures are on screen for each frame the game makes: 2x doubles them. Needs an upscaler. FSR and DittoSR make 2x at most.",
            ["reflex"] = "The graphics driver starts each frame as late as it can, so what you press shows sooner. Boost also keeps the card at its highest clock. NVIDIA cards only.",
            ["motion_blur_limit"] = "The longest a blur can get. The game's own is 16.",
            ["motion_blur_scale"] = "How strong the blur is. The game's own is 1.",
            ["texture_detail"] = "Asks for textures one or two levels coarser than the game wants, at every distance. Each level down saves about three quarters of the nearest textures' video memory: for a card whose memory fills.",
            ["nvapi_cvv"] = "For NVIDIA cards with Resizable BAR where Windows lacks GPU upload heaps: RTX 20, or RTX 30 to 50 on Windows 10 or Windows 11 before 24H2. Read when the game starts.",
            ["hud_placement"] = "Experimental: where the radar sits on an ultrawide screen.",
            ["hud_scale"] = "Experimental: the radar's size, from its bottom left corner.",
            ["first_person"] = "The view from the character's eyes, on foot and driving. F7 switches it in the game. Game build 1.0.2.1 only.",
            ["graphics_quality_preset"] = "larp found nothing in the game that reads this.",
            ["desired_fps"] = "larp found nothing in the game that reads this.",
            ["texture_quality"] = "larp found nothing in the game that reads this.",
            ["sharpen_intensity"] = "larp found nothing in the game that reads this.",
            ["imposter_quality"] = "The flat stand-ins the game draws in place of far away objects.",
            ["subsurface_scatter_quality"] = "Light passing under skin and similar surfaces.",
            ["alpha_transmission"] = "Light through leaves, cloth and other thin surfaces.",
            ["deepsurface_quality"] = "Snow, mud and sand that give way underfoot and under wheels.",
            ["pom_quality"] = "Depth drawn onto flat surfaces such as bricks and cobbles.",
            ["small_cull_threshold"] = "Objects smaller than this aren't drawn: higher draws fewer.",
            ["vehicle_hd_count"] = "How many vehicles can be in high detail at once.",
            ["lens_flares_screen_res_div_exponent"] = "Each step halves the lens flares' resolution.",
            ["decoration_texture_shift"] = "Each step halves the resolution of decoration textures.",
            ["texture_level_bias"] = "Below 0 textures are sharper, above 0 blurrier.",
            ["texture_upgrades_a_frame"] = "How many textures the game may sharpen in one frame, at most.",
            ["ssro_sample_count"] = "Samples for screen-space reflections and shading: more is smoother and slower.",
            ["async_compute_enabled"] = "Lets the game run some of its work on the card's compute queue, beside the drawing.",
            ["transfer_queues_enabled"] = "Lets the game copy data on the card's own copy queues.",
            ["bvh_quality"] = "The detail of the scene the game traces its rays through.",
            ["vrs_enabled"] = "Shades parts of the picture in less detail where it hardly shows: on saves work.",
            ["damage_models_enabled"] = "Dents and damage on vehicles and objects.",
            ["volumetrics_raymarch_resolution_unclamped"] = "Fog and light shafts at full resolution.",
            ["map_msaa"] = "Smooth edges on the map.",
        };

        /// <summary>The groups in order: their key and title.</summary>
        public static readonly (string Key, string Title)[] Groups =
        {
            ("picture", "PICTURE"), ("framegen", "FRAME GENERATION"), ("distance", "RENDER DISTANCE"), ("quality", "QUALITY"),
            ("shadows", "SHADOWS AND RAY TRACING"), ("reflections", "REFLECTIONS"), ("water", "WATER AND FOG"),
            ("effects", "SCREEN EFFECTS"), ("textures", "TEXTURES"), ("memory", "MEMORY"), ("display", "DISPLAY"),
        };

        /// <summary>The groups with a "lowest" button: every option there to the least the game does.</summary>
        public static readonly HashSet<string> LowestGroups = new HashSet<string> { "distance", "quality", "shadows", "reflections", "water", "effects" };

        /// <summary>Options "lowest" leaves alone: their first value isn't less work (the frame rate, the preset number,
        /// the work queues) or isn't less detail (the vehicle bias, the texture upgrades a frame).</summary>
        static readonly HashSet<string> NotLowered = new HashSet<string>
        {
            "desired_fps", "graphics_quality_preset", "async_compute_enabled", "transfer_queues_enabled", "vehicle_lod_bias",
            "texture_upgrades_a_frame", "sharpen_intensity", "map_msaa",
        };

        /// <summary>The least the game does for an option, or null when "lowest" leaves it: off for a switch (on for
        /// one that saves work: variable-rate shading), low for a quality, the smallest distance or size.</summary>
        public static string Lowest(Option o)
        {
            if (NotLowered.Contains(o.Key)) return null;
            if (o.Key == "vrs_enabled") return "on";
            if (o.Key == "motion_blur") return "off";
            if (o.Group == "effects") return null; // the blur's limit and scale only matter with it on
            return o.Values[0];
        }

        /// <summary>The preset's value for an option, or null when the preset leaves it: the game's quality levels, and
        /// texture detail.</summary>
        public static string PresetValue(string preset, Option o)
        {
            if (preset == "default") return o.IsQuality || o.Key == "texture_detail" ? "default" : null;
            if (o.IsQuality) return preset;
            if (o.Key == "texture_detail") return preset == "low" ? "2 levels down" : preset == "medium" ? "1 level down" : "full";
            return null;
        }

        // ---------------------------------------------------------------- auto-detect

        public sealed class Card { public string Name; public long Memory; public bool Nvidia, Amd, Intel, Rtx; public int RtxSeries; }

        /// <summary>The graphics card with the most video memory, from the display adapters' registry keys (their
        /// qwMemorySize, which unlike WMI isn't cut at 4 GB), or null.</summary>
        public static Card DetectCard()
        {
            Card best = null;
            try
            {
                using (var cls = Registry.LocalMachine.OpenSubKey(@"SYSTEM\CurrentControlSet\Control\Class\{4d36e968-e325-11ce-bfc1-08002be10318}"))
                    foreach (string sub in cls?.GetSubKeyNames() ?? new string[0])
                    {
                        if (sub.Length != 4 || !sub.All(char.IsDigit)) continue;
                        try
                        {
                            using (var k = cls.OpenSubKey(sub))
                            {
                                string name = k?.GetValue("DriverDesc") as string;
                                if (string.IsNullOrEmpty(name)) continue;
                                long mem = 0;
                                object q = k.GetValue("HardwareInformation.qwMemorySize");
                                if (q is long l) mem = l;
                                else if (q is byte[] qb && qb.Length >= 8) mem = BitConverter.ToInt64(qb, 0);
                                if (mem <= 0)
                                {
                                    object d = k.GetValue("HardwareInformation.MemorySize");
                                    if (d is int i) mem = (uint)i;
                                    else if (d is byte[] db && db.Length >= 4) mem = BitConverter.ToUInt32(db, 0);
                                }
                                var c = Describe(name, mem);
                                if (best == null || c.Memory > best.Memory) best = c;
                            }
                        }
                        catch { }
                    }
            }
            catch { }
            return best;
        }

        public static Card Describe(string name, long memory)
        {
            string n = name.ToUpperInvariant();
            var c = new Card { Name = name, Memory = memory, Nvidia = n.Contains("NVIDIA") || n.Contains("GEFORCE") || n.Contains("RTX"), Amd = n.Contains("AMD") || n.Contains("RADEON"), Intel = n.Contains("INTEL") || n.Contains(" ARC") };
            var m = System.Text.RegularExpressions.Regex.Match(n, @"RTX\s*(\d)(\d)\d\d");
            c.Rtx = c.Nvidia && n.Contains("RTX");
            if (m.Success) c.RtxSeries = int.Parse(m.Groups[1].Value + "0");
            return c;
        }

        /// <summary>Settings for this PC: a preset by video memory, the upscaler the card has (DLSS on an RTX card, else
        /// FSR), its mode by memory, Reflex on NVIDIA, texture detail by the preset, and the
        /// largest resolution larp offers that fits the screen. Returns the values and a line on why.</summary>
        public static (Dictionary<string, string> Values, string Why) Detect(Card card, int screenW, int screenH, string[] resolutions)
        {
            var v = new Dictionary<string, string>();
            double gb = card == null ? 0 : card.Memory / 1073741824.0;
            string preset = gb >= 12 ? "high" : gb >= 8 ? "medium" : "low";
            if (gb >= 16 && card != null && card.Rtx && card.RtxSeries >= 40) preset = "ultra";
            foreach (var o in Options) { string p = PresetValue(preset, o); if (p != null && p != "default") v[o.Key] = p; }
            v["upscaler"] = card != null && card.Rtx ? "dlss" : "fsr";
            v["upscaler_mode"] = gb >= 12 ? "quality" : gb >= 8 ? "balanced" : "performance";
            v["reflex"] = card != null && card.Nvidia ? "on" : "off";
            v["frame_generation"] = "off";
            var res = resolutions
                .Select(r => { var p = r.Split('x'); return (Text: r, W: int.Parse(p[0]), H: int.Parse(p[1])); })
                .Where(r => r.W <= screenW && r.H <= screenH && Math.Abs((double)r.W / r.H - (double)screenW / screenH) < 0.05)
                .OrderByDescending(r => r.W).FirstOrDefault();
            if (res.Text != null) v["resolution"] = res.Text;
            string why = card == null
                ? "no graphics card found in the registry: the low preset, FSR"
                : card.Name + ", " + Math.Round(gb, 1).ToString(System.Globalization.CultureInfo.InvariantCulture) + " GB: the " + preset + " preset, " + v["upscaler"].ToUpperInvariant() + " " + v["upscaler_mode"]
                  + (res.Text != null ? ", " + res.Text : "");
            return (v, why);
        }
    }
}
