using System.Collections.Generic;
using System.IO;
using System.Linq;
using TankArena.Game;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;

namespace TankArena.EditorTools
{
    /// <summary>
    /// Builds the game's assets and scene from code, so the whole setup is reviewable in source:
    ///   Unity.exe -batchmode -quit -projectPath . -executeMethod TankArena.EditorTools.ProjectSetup.RunBatch
    /// </summary>
    public static class ProjectSetup
    {
        public const string ScenePath = "Assets/TankArena/Scenes/Arena.unity";
        private const string DataDir = "Assets/TankArena/Data";
        private const string KenneyDir = "Assets/TankArena/Art/Kenney";
        private const string AudioDir = "Assets/TankArena/Audio";

        [MenuItem("Tank Arena/Rebuild Scene and Assets")]
        public static void Rebuild()
        {
            GameArt art = BuildArt();
            var kit = UiSetup.BuildKit(art);
            BuildScene(art, kit);
            Debug.Log("ProjectSetup: scene and assets rebuilt.");
        }

        public static void RunBatch()
        {
            try
            {
                Rebuild();
                EditorApplication.Exit(0);
            }
            catch (System.Exception e)
            {
                Debug.LogException(e);
                EditorApplication.Exit(1);
            }
        }

        private static Sprite S(string name)
        {
            string path = $"{KenneyDir}/{name}.png";
            var sprite = AssetDatabase.LoadAssetAtPath<Sprite>(path);
            if (sprite == null) throw new FileNotFoundException($"Sprite not found: {path}");
            return sprite;
        }

        private static GameArt BuildArt()
        {
            Directory.CreateDirectory(DataDir);
            string artPath = $"{DataDir}/GameArt.asset";
            var art = AssetDatabase.LoadAssetAtPath<GameArt>(artPath);
            if (art == null)
            {
                art = ScriptableObject.CreateInstance<GameArt>();
                AssetDatabase.CreateAsset(art, artPath);
            }

            art.Floor = new[] { S("tileSand1"), S("tileSand2") };
            art.Wall = S("crateMetal");
            art.Crate = S("crateWood");
            art.Teams = new[]
            {
                new TeamArt { Name = "Blue", Color = new Color(0.35f, 0.66f, 1f), Body = S("tankBody_blue_outline"), Barrel = S("tankBlue_barrel1_outline"), Bullet = S("bulletBlue1_outline") },
                new TeamArt { Name = "Red", Color = new Color(1f, 0.42f, 0.35f), Body = S("tankBody_red_outline"), Barrel = S("tankRed_barrel1_outline"), Bullet = S("bulletRed1_outline") },
            };
            art.WreckBody = S("tankBody_dark_outline");
            art.Explosion = Enumerable.Range(1, 5).Select(i => S($"explosion{i}")).ToArray();
            art.Smoke = Enumerable.Range(1, 5).Select(i => S($"explosionSmoke{i}")).ToArray();
            art.MuzzleFlash = S("shotOrange");
            art.Tracks = S("tracksSmall");

            string matPath = $"{DataDir}/Flash.mat";
            var flash = AssetDatabase.LoadAssetAtPath<Material>(matPath);
            if (flash == null)
            {
                flash = new Material(Shader.Find("GUI/Text Shader")) { name = "Flash" };
                AssetDatabase.CreateAsset(flash, matPath);
            }
            art.FlashMaterial = flash;

            string linePath = $"{DataDir}/Line.mat";
            var line = AssetDatabase.LoadAssetAtPath<Material>(linePath);
            if (line == null)
            {
                line = new Material(Shader.Find("Sprites/Default")) { name = "Line" };
                AssetDatabase.CreateAsset(line, linePath);
            }
            art.LineMaterial = line;

            EditorUtility.SetDirty(art);
            AssetDatabase.SaveAssets();
            return art;
        }

        private static void BuildScene(GameArt art, TankArena.Game.Ui.UiKit kit)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(ScenePath));
            Scene scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);

            var camGo = new GameObject("Main Camera") { tag = "MainCamera" };
            var cam = camGo.AddComponent<Camera>();
            cam.orthographic = true;
            cam.orthographicSize = 8f;
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = new Color32(0x12, 0x1a, 0x2b, 0xff);
            cam.transform.position = new Vector3(12f, 7.6f, -10f);
            camGo.AddComponent<AudioListener>();

            var root = new GameObject("Game");
            var game = root.AddComponent<GameController>();
            game.Art = art;
            game.Camera = cam;
            var dev = root.AddComponent<DevView>();
            dev.Game = game;
            AddSounds(root, game);
            UiSetup.AddToScene(root, game, kit);

            EditorSceneManager.SaveScene(scene, ScenePath);
            EditorBuildSettings.scenes = new[] { new EditorBuildSettingsScene(ScenePath, true) };

            // 2D project defaults: no lighting work, sprites sorted by order only.
            GraphicsSettings.transparencySortMode = TransparencySortMode.Orthographic;
        }

        /// <summary>Adds the sound player with every clip from Tools/make_sounds.py.</summary>
        private static void AddSounds(GameObject root, GameController game)
        {
            var sfx = root.AddComponent<GameSfx>();
            sfx.Game = game;
            sfx.Fire = Clip("fire");
            sfx.Bounce = Clip("bounce");
            sfx.Hit = Clip("hit");
            sfx.Explode = Clip("explode");
            sfx.Crate = Clip("crate");
            sfx.Clash = Clip("clash");
            sfx.Fizzle = Clip("fizzle");
            sfx.Go = Clip("go");
            sfx.Round = Clip("round");
            sfx.Match = Clip("match");
            sfx.Take = Clip("take");
            sfx.Click = Clip("click");
        }

        private static AudioClip Clip(string name)
        {
            string path = $"{AudioDir}/{name}.wav";
            var importer = AssetImporter.GetAtPath(path) as AudioImporter;
            if (importer == null) throw new FileNotFoundException($"Sound not found: {path} (run Tools/make_sounds.py)");
            AudioImporterSampleSettings settings = importer.defaultSampleSettings;
            settings.loadType = AudioClipLoadType.DecompressOnLoad;
            settings.compressionFormat = AudioCompressionFormat.Vorbis;
            settings.quality = 0.6f;
            importer.defaultSampleSettings = settings;
            importer.forceToMono = true;
            importer.SaveAndReimport();
            return AssetDatabase.LoadAssetAtPath<AudioClip>(path);
        }
    }
}
