using System;
using UnityEngine;

namespace WesternLemegeton.Passives
{
    // Raw: 그대로 더함 / Percent: % 합산 / Reduce: 피해·쿨타임 감소 % 합산. 합계 100%면 0이 됩니다.
    public enum SealModifierType { Raw, Percent, Reduce }

    // 조건 없이 항상 적용되는 능력치입니다.
    [Serializable]
    public struct SealModifier
    {
        public string Stat;
        public float Value;
        public SealModifierType Type;
    }

    // 조건부 효과의 수치입니다. 코드는 Key로 값을 찾고, 밸런스 수치는 Inspector에서 바꿉니다.
    [Serializable]
    public struct SealParameter
    {
        public string Key;
        public float Value;
        [Tooltip("켜면 중첩 수만큼 곱합니다. 지속 시간·거리·발동 조건은 끕니다.")]
        public bool Stacks;
        [Tooltip("켜면 '강화' 인장의 영향을 받습니다. 확률·횟수·조건은 끕니다.")]
        public bool Amplified;
    }

    // PassiveSO.scriptName에 적는 값입니다. 이 접두어가 붙은 효과는 SealEffects가 처리합니다.
    public static class SealKeys
    {
        public const string Prefix = "Seal/";
        public static bool IsSeal(string scriptName) =>
            !string.IsNullOrEmpty(scriptName) && scriptName.StartsWith(Prefix, StringComparison.Ordinal);

        public const string RavenTime = "Seal/RavenTime", RavenRhythm = "Seal/RavenRhythm", Thorns = "Seal/Thorns",
            Rest = "Seal/Rest", Reroll = "Seal/Reroll", Lifesteal = "Seal/Lifesteal", HurtHeal = "Seal/HurtHeal",
            StageRush = "Seal/StageRush", StageGuard = "Seal/StageGuard", EighthCrit = "Seal/EighthCrit",
            Reward = "Seal/Reward", KillReload = "Seal/KillReload", Wounded = "Seal/Wounded", DodgeSpeed = "Seal/DodgeSpeed",
            DodgeDamage = "Seal/DodgeDamage", Shield = "Seal/Shield", Pierce = "Seal/Pierce", Growth = "Seal/Growth",
            Wealth = "Seal/Wealth", Weakness = "Seal/Weakness", RavenApart = "Seal/RavenApart", RavenFocus = "Seal/RavenFocus",
            Survive = "Seal/Survive", LastStand = "Seal/LastStand", MoveToAttack = "Seal/MoveToAttack",
            MoveToSpeed = "Seal/MoveToSpeed", Roll = "Seal/Roll", SpeedToAttack = "Seal/SpeedToAttack",
            SpeedToCrit = "Seal/SpeedToCrit", SpeedToDodge = "Seal/SpeedToDodge", Giant = "Seal/Giant",
            KillCooldown = "Seal/KillCooldown", Bleed = "Seal/Bleed", KillAmmo = "Seal/KillAmmo", Print = "Seal/Print",
            Afterimage = "Seal/Afterimage", AllStats = "Seal/AllStats", KillHeal = "Seal/KillHeal", Cycle = "Seal/Cycle",
            Amplify = "Seal/Amplify", Execute = "Seal/Execute";
    }

    // 인장이 새로 사용하는 능력치 이름입니다.
    public static class SealStats
    {
        public const string DamageTaken = "DamageTaken", DodgeCooldown = "DodgeCooldown", SkillCooldown = "SkillCooldown",
            RavenCooldown = "RavenCooldown", DodgeDistance = "DodgeDistance", CopperGain = "CopperGain",
            Reload = "GunReload", RavenDuration = "CrowDuration";
    }
}
