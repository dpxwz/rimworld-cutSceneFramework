using System;
using HarmonyLib;
using UnityEngine;
using Verse;

namespace CutsceneFramework
{
    public sealed class CutsceneFrameworkSettings : ModSettings
    {
        public bool showEscSkipHint = true;
        public bool enableLetterbox = true;
        public float typewriterSpeedMultiplier = 1f;
        public DialogueOverlaySpeed dialogueOverlaySpeed = DialogueOverlaySpeed.KeepCurrent;

        public override void ExposeData()
        {
            base.ExposeData();
            Scribe_Values.Look(ref showEscSkipHint, "showEscSkipHint", defaultValue: true);
            Scribe_Values.Look(ref enableLetterbox, "enableLetterbox", defaultValue: true);
            Scribe_Values.Look(ref typewriterSpeedMultiplier, "typewriterSpeedMultiplier", defaultValue: 1f);
            Scribe_Values.Look(ref dialogueOverlaySpeed, "dialogueOverlaySpeed", defaultValue: DialogueOverlaySpeed.KeepCurrent);
        }
    }

    public sealed class CutsceneFrameworkMod : Mod
    {
        public const string HarmonyId = "alan.cutsceneframework";

        private static CutsceneFrameworkSettings settings;
        public static CutsceneFrameworkSettings Settings => settings ??= new CutsceneFrameworkSettings();

        private static readonly DialogueOverlaySpeed[] OverlaySpeedChoices =
        {
            DialogueOverlaySpeed.KeepCurrent,
            DialogueOverlaySpeed.Normal,
            DialogueOverlaySpeed.Pause
        };

        public CutsceneFrameworkMod(ModContentPack content) : base(content)
        {
            settings = GetSettings<CutsceneFrameworkSettings>();

            try
            {
                Harmony harmony = new Harmony(HarmonyId);
                harmony.PatchAll(typeof(CutsceneFrameworkMod).Assembly);
            }
            catch (Exception ex)
            {
                Log.Error($"[CutsceneFramework] Failed to apply Harmony patches: {ex}");
            }
        }

        public override string SettingsCategory()
        {
            return "CF_SettingsCategory".CanTranslate()
                ? "CF_SettingsCategory".Translate().ToString()
                : "Cutscene Framework (过场动画框架)";
        }

        public override void DoSettingsWindowContents(Rect inRect)
        {
            Listing_Standard listing = new Listing_Standard();
            listing.Begin(inRect);

            string escLabel = "CF_Setting_ShowEscHint".CanTranslate()
                ? "CF_Setting_ShowEscHint".Translate().ToString()
                : "显示右上角 [ESC] 退出过场提示";
            string escDesc = "CF_Setting_ShowEscHintDesc".CanTranslate()
                ? "CF_Setting_ShowEscHintDesc".Translate().ToString()
                : "开启后，允许跳过的过场动画会在右上角柔和提示可按 ESC 退出（ESC 功能本身不受影响）。";
            listing.CheckboxLabeled(escLabel, ref Settings.showEscSkipHint, escDesc);

            listing.Gap(6f);

            string lbLabel = "CF_Setting_EnableLetterbox".CanTranslate()
                ? "CF_Setting_EnableLetterbox".Translate().ToString()
                : "允许显示上下电影宽银幕黑边 (Letterbox)";
            string lbDesc = "CF_Setting_EnableLetterboxDesc".CanTranslate()
                ? "CF_Setting_EnableLetterboxDesc".Translate().ToString()
                : "关闭后将全局隐藏过场动画的上下电影黑边遮幅。";
            listing.CheckboxLabeled(lbLabel, ref Settings.enableLetterbox, lbDesc);

            listing.Gap(12f);

            string speedLabel = "CF_Setting_TypewriterSpeed".CanTranslate()
                ? "CF_Setting_TypewriterSpeed".Translate(Settings.typewriterSpeedMultiplier.ToString("0.0") + "x").ToString()
                : $"打字机文字显现速度倍率: {Settings.typewriterSpeedMultiplier:0.0}x";
            listing.Label(speedLabel);
            Settings.typewriterSpeedMultiplier = (float)Math.Round(listing.Slider(Settings.typewriterSpeedMultiplier, 0.25f, 3.0f), 2);

            listing.Gap(12f);
            listing.Label("CF_Setting_DialogueOverlaySpeed".Translate());
            foreach (DialogueOverlaySpeed speed in OverlaySpeedChoices)
            {
                if (listing.RadioButton(("CF_DialogueOverlaySpeed_" + speed).Translate(), Settings.dialogueOverlaySpeed == speed, tabIn: 16f))
                {
                    Settings.dialogueOverlaySpeed = speed;
                }
            }

            listing.Gap(14f);
            if (listing.ButtonText("CF_Setting_ResetDefaults".CanTranslate() ? "CF_Setting_ResetDefaults".Translate().ToString() : "恢复默认设置", widthPct: 0.28f))
            {
                Settings.showEscSkipHint = true;
                Settings.enableLetterbox = true;
                Settings.typewriterSpeedMultiplier = 1f;
                Settings.dialogueOverlaySpeed = DialogueOverlaySpeed.KeepCurrent;
            }

            listing.End();
        }
    }
}
