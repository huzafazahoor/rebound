using TMPro;
using UnityEngine;

namespace TankArena.Game.Ui
{
    /// <summary>
    /// The Layer Lab "GUI Pro - Casual Game" pieces the game's UI is built from (fonts, button and
    /// frame sprites, icons), plus the team colours. Filled in by ProjectSetup from the GameKit
    /// submodule, so the screens can be composed in code.
    /// </summary>
    public sealed class UiKit : ScriptableObject
    {
        [Header("Fonts")]
        public TMP_FontAsset Display;        // Lilita One with a baked outline, for titles, buttons and numbers
        public TMP_FontAsset DisplaySmall;   // the same at a smaller sampling size, for name tags and captions
        public TMP_FontAsset Body;           // plain sans for the Dev View's dense text

        [Header("Buttons")]
        public Sprite ButtonBlue;
        public Sprite ButtonYellow;
        public Sprite ButtonRed;
        public Sprite ButtonGreen;
        public Sprite ButtonGray;
        public Sprite ButtonPurple;
        public Sprite ButtonCircle;
        public Sprite ButtonSquare;

        [Header("Frames")]
        public Sprite Panel;
        public Sprite Popup;
        public Sprite Pill;
        public Sprite TimerBg;
        public Sprite Tab;
        public Sprite TabFocus;
        public Sprite RibbonBlue;
        public Sprite RibbonOrange;
        public Sprite RibbonYellow;
        public Sprite ActionBlue;
        public Sprite ActionOrange;
        public Sprite ActionPurple;
        public Sprite ActionRed;
        public Sprite VsText;
        public Sprite Glow;
        public Sprite TitleLine;

        [Header("Sliders and switches")]
        public Sprite SliderBg;
        public Sprite SliderFill;
        public Sprite SliderHandle;
        public Sprite SwitchOnFrame;
        public Sprite SwitchOnHandle;
        public Sprite SwitchOffFrame;
        public Sprite SwitchOffHandle;
        public Sprite BarBg;
        public Sprite BarFill;

        [Header("Icons")]
        public Sprite IconPlay;
        public Sprite IconPause;
        public Sprite IconTuning;
        public Sprite IconEye;
        public Sprite IconNew;
        public Sprite IconClose;
        public Sprite IconCrown;
        public Sprite IconBattle;
        public Sprite IconDice;
        public Sprite IconSkull;
        public Sprite IconSound;
        public Sprite IconSoundOff;

        [Header("Tanks")]
        public GameArt Art;

        // Team colours used across the UI (text, bars, slider fills).
        public static readonly Color Blue = new Color32(0x4d, 0xb3, 0xff, 0xff);
        public static readonly Color BlueLight = new Color32(0x9c, 0xd2, 0xff, 0xff);
        public static readonly Color Red = new Color32(0xff, 0x5f, 0x52, 0xff);
        public static readonly Color RedLight = new Color32(0xff, 0xb4, 0xab, 0xff);
        public static readonly Color Gold = new Color32(0xff, 0xc9, 0x3c, 0xff);
        public static readonly Color Grey = new Color32(0xb4, 0xbe, 0xd4, 0xff);
        public static readonly Color Navy = new Color32(0x0c, 0x1f, 0x45, 0xff);
        public static readonly Color NavyGlass = new Color(0.03f, 0.07f, 0.17f, 0.86f);
        public static readonly Color Green = new Color32(0x6a, 0xe0, 0x4b, 0xff);

        public static Color TeamColor(int team) => team == 0 ? Blue : Red;
        public static Color TeamLight(int team) => team == 0 ? BlueLight : RedLight;
        public static string TeamName(int team) => team == 0 ? "BLUE" : "RED";
        public static string Hex(Color c) => "#" + ColorUtility.ToHtmlStringRGB(c);
    }
}
