using System;
using System.Collections.Generic;
using UnityEngine;
namespace WesternLemegeton.Passives
{
    [CreateAssetMenu(fileName = "Passive_000", menuName = "Game/Passive/Passive Data")]
    public class PassiveSO : ScriptableObject
    {
        [Header("Identity")]
        [SerializeField] private int passiveID;
        [SerializeField] private string passiveIconResource;
        [SerializeField] private Sprite icon;

        [Header("Text")]
        [SerializeField] private string nameStringKey;
        [TextArea(2, 5)]
        [SerializeField] private string descriptionStringKey;

        [Header("Data")]
        [SerializeField] private PassiveRarity rarity;
        [SerializeField] private string statType;
        [SerializeField] private PassiveCategory category;
        [SerializeField] private float value;
        [SerializeField] private bool hasValue;
        [SerializeField] private PassiveValueType valueType;

        [Header("Ability / Shift")]
        [SerializeField] private string scriptName;

        [Header("Seal")]
        [Tooltip("켜면 1개까지만 보유합니다. 끄면 같은 인장을 무한히 중첩할 수 있습니다.")]
        [SerializeField] private bool singleOnly;
        [Tooltip("조건 없이 항상 적용되는 능력치")]
        [SerializeField] private SealModifier[] sealModifiers = Array.Empty<SealModifier>();
        [Tooltip("조건부 효과의 수치. Key는 코드가 찾는 이름이므로 바꾸지 말고 Value만 조절하세요.")]
        [SerializeField] private SealParameter[] sealParameters = Array.Empty<SealParameter>();

        public int PassiveID => passiveID;
        public string PassiveIconResource => passiveIconResource;
        public Sprite Icon => icon;
        public string NameStringKey => nameStringKey;
        public string DescriptionStringKey => descriptionStringKey;
        public PassiveRarity Rarity => rarity;
        public string StatType => statType;
        public PassiveCategory Category => category;
        public float Value => value;
        public bool HasValue => hasValue;
        public PassiveValueType ValueType => valueType;
        public string ScriptName => scriptName;
        public bool Stackable => !singleOnly;
        public IReadOnlyList<SealModifier> SealModifiers => sealModifiers;
        public IReadOnlyList<SealParameter> SealParameters => sealParameters;

#if UNITY_EDITOR
        public void ApplyImportedData(
            int importedPassiveID,
            string importedIconResource,
            Sprite importedIcon,
            bool replaceIcon,
            string importedNameStringKey,
            string importedDescriptionStringKey,
            PassiveRarity importedRarity,
            string importedStatType,
            PassiveCategory importedCategory,
            float importedValue,
            bool importedHasValue,
            PassiveValueType importedValueType,
            string importedScriptName)
        {
            passiveID = importedPassiveID;
            passiveIconResource = importedIconResource ?? string.Empty;

            if (replaceIcon)
            {
                icon = importedIcon;
            }

            nameStringKey = importedNameStringKey ?? string.Empty;
            descriptionStringKey = importedDescriptionStringKey ?? string.Empty;
            rarity = importedRarity;
            statType = importedStatType ?? string.Empty;
            category = importedCategory;
            value = importedValue;
            hasValue = importedHasValue;
            valueType = importedValueType;
            scriptName = importedScriptName ?? string.Empty;
        }
#endif
    }
}
