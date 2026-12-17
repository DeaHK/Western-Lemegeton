// TEMP(spine-locomotion-only): 대기/달리기 스파인을 Hunter 프리팹에 연결하는 일회용 설정 스크립트.
// 유니티가 스크립트를 다시 읽을 때 자동으로 한 번 실행되고, 이미 연결돼 있으면 아무것도 하지 않는다.
// 메뉴 Western Lemegeton > Authoring > Setup Hunter Spine Locomotion (Temp) 로 다시 만들 수도 있다.
// 모든 동작이 스파인으로 교체되면 이 파일은 지워도 된다.
using System.Collections.Generic;
using UnityEditor;
using UnityEditor.Build;
using UnityEngine;
using Spine.Unity;

namespace WesternLemegeton.EditorTools
{
    [InitializeOnLoad]
    public static class SpineHunterLocomotionSetup
    {
        const string Folder = "Assets/Editable/Actors/Hunter_Spine/Locomotion";
        const string PrefabPath = "Assets/Editable/Actors/Hunter.prefab";
        internal const string ChildName = "Spine_Locomotion_TEMP";
        const string OldChildName = "Spine_Run_TEMP"; // 달리기만 있던 1차 버전의 오브젝트 이름. 발견하면 지운다.
        const string Define = "WNN_SPINE";
        const float TargetHeight = 1.9f;              // 기존 스프라이트의 키(프리팹 로컬 단위)
        const string RetryKey = "SpineHunterLocomotionSetup.ImportRetries";

        // 게임 상태 이름(ActorPresentation의 State) → 스파인 파일 안의 애니메이션 이름.
        // RunBack은 위쪽(오른쪽 위/위/왼쪽 위)으로 달릴 때 쓰는 뒷모습 달리기다.
        static readonly (string State, string Animation)[] Bindings =
        {
            ("Idle", "반측면 앞 대기"),
            ("Run", "반측면 앞 달리기"),
            ("RunBack", "반측면 뒤 대각선가기"),
        };

        static SpineHunterLocomotionSetup() { EditorApplication.delayCall += () => Run(false); }

        [MenuItem("Western Lemegeton/Authoring/Setup Hunter Spine Locomotion (Temp)")]
        public static void Rebuild() { SessionState.SetInt(RetryKey, 0); Run(true); }

        static void Log(string message) { Debug.Log("[SpineHunterLocomotionSetup] " + message); }
        static void Error(string message) { Debug.LogError("[SpineHunterLocomotionSetup] " + message); }

        static void Run(bool rebuild)
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode || EditorApplication.isCompiling) return;

            // 1) WNN_SPINE 기호: SpineAnimationDriver의 실제 스파인 코드가 이 기호가 있어야 컴파일된다.
            var target = NamedBuildTarget.FromBuildTargetGroup(EditorUserBuildSettings.selectedBuildTargetGroup);
            string defines = PlayerSettings.GetScriptingDefineSymbols(target);
            if (System.Array.IndexOf(defines.Split(';'), Define) < 0)
            {
                PlayerSettings.SetScriptingDefineSymbols(target, string.IsNullOrEmpty(defines) ? Define : defines + ";" + Define);
                Log("Scripting Define Symbols에 " + Define + " 추가 (" + target.TargetName + "). 다시 컴파일된 뒤 이어서 진행한다.");
                return;
            }

            // 2) 스파인 데이터 에셋: 런타임이 skel/atlas를 가져오면서 자동으로 만든다.
            var data = FindData();
            if (!data)
            {
                int tries = SessionState.GetInt(RetryKey, 0);
                if (tries >= 3) { Error("SkeletonDataAsset을 찾지 못했다: " + Folder); return; }
                SessionState.SetInt(RetryKey, tries + 1);
                Log("스파인 파일 다시 가져오기 시도 " + (tries + 1));
                AssetDatabase.ImportAsset(Folder, ImportAssetOptions.ForceUpdate | ImportAssetOptions.ImportRecursive);
                EditorApplication.delayCall += () => Run(rebuild);
                return;
            }

            FixTextures(data);

            // 스파인 파일 안에 필요한 애니메이션이 실제로 있는지 먼저 확인한다. 이름이 한 글자라도 다르면 재생되지 않는다.
            var skeletonData = data.GetSkeletonData(true);
            if (skeletonData == null) { Error("스파인 데이터를 읽지 못했다: " + AssetDatabase.GetAssetPath(data)); return; }
            foreach (var pair in Bindings)
                if (skeletonData.FindAnimation(pair.Animation) == null)
                {
                    var names = new List<string>();
                    foreach (var a in skeletonData.Animations) names.Add(a.Name);
                    Error("애니메이션 '" + pair.Animation + "'이 스파인 파일에 없다. 들어 있는 이름: " + string.Join(", ", names));
                    return;
                }

            // 3) Hunter 프리팹 연결
            var root = PrefabUtility.LoadPrefabContents(PrefabPath);
            try
            {
                var presentation = root.GetComponent<ActorPresentation>();
                if (!presentation || !presentation.CustomVisual) { Error("ActorPresentation 또는 Custom Visual 슬롯이 없다."); return; }
                var existing = presentation.CustomVisual.Find(ChildName);
                if (existing && !rebuild) return; // 이미 연결됨
                if (existing) Object.DestroyImmediate(existing.gameObject);
                var old = presentation.CustomVisual.Find(OldChildName);
                if (old) Object.DestroyImmediate(old.gameObject);

                var go = new GameObject(ChildName);
                go.transform.SetParent(presentation.CustomVisual, false);
                SkeletonAnimation.AddToGameObject(go, data);
                var animation = go.GetComponent<SkeletonAnimation>();
                animation.AnimationName = Bindings[0].Animation; // 처음에는 대기 동작
                animation.loop = true;

                // 크기: 스파인 원본 키를 기존 스프라이트 키에 맞춘다. 발바닥은 스파인 원점(0)에 있다.
                // 스파인 원본은 세 동작 모두 왼쪽을 보고 있고 기존 스프라이트는 오른쪽이 기본이라 X를 뒤집는다.
                float s = TargetHeight / (skeletonData.Height * data.scale);
                go.transform.localScale = new Vector3(-s, s, 1);
                go.transform.localPosition = Vector3.zero;

                var driver = root.GetComponent<SpineAnimationDriver>();
                if (!driver) driver = root.AddComponent<SpineAnimationDriver>();
                var serializedDriver = new SerializedObject(driver);
                var skeletonProperty = serializedDriver.FindProperty("Skeleton");
                if (skeletonProperty == null) { Error("SpineAnimationDriver.Skeleton 칸이 없다. " + Define + " 기호가 적용됐는지 확인."); return; }
                skeletonProperty.objectReferenceValue = animation;
                serializedDriver.ApplyModifiedPropertiesWithoutUndo();

                presentation.UseCustomVisual = true;
                presentation.SpineRunOnly = false;
                presentation.SpineLocomotionOnly = true;
                presentation.AnimationDriver = driver;

                // 상태 → 애니메이션 이름 연결. 목록에 이미 있는 상태는 이름만 바꾸고, 없는 상태(RunBack)는 새로 추가한다.
                var list = new List<MotionBinding>(presentation.Animations);
                foreach (var pair in Bindings)
                {
                    var found = list.Find(b => b.State == pair.State);
                    if (found != null) { found.Animation = pair.Animation; found.Loop = true; }
                    else list.Add(new MotionBinding(pair.State, pair.Animation, true));
                }
                presentation.Animations = list.ToArray();

                PrefabUtility.SaveAsPrefabAsset(root, PrefabPath);
                Log("Hunter 프리팹 연결 완료. data=" + AssetDatabase.GetAssetPath(data) + " dataScale=" + data.scale + " sourceHeight=" + skeletonData.Height + " childScale=" + s);
            }
            finally { PrefabUtility.UnloadPrefabContents(root); }
        }

        // 스파인 머티리얼에 그림(텍스처)이 비어 있으면 atlas 파일에 적힌 순서대로 png를 다시 연결한다.
        // 처음 가져올 때 png보다 atlas가 먼저 처리되면 머티리얼이 빈 채로 만들어져 캐릭터가 보이지 않는다.
        static void FixTextures(SkeletonDataAsset data)
        {
            bool changed = false;
            foreach (var atlasBase in data.atlasAssets)
            {
                var atlas = atlasBase as SpineAtlasAsset;
                if (!atlas || !atlas.atlasFile) continue;
                var pages = new List<string>();
                bool pma = atlas.atlasFile.text.Contains("pma:true");
                foreach (string line in atlas.atlasFile.text.Split('\n')) { string t = line.Trim(); if (t.EndsWith(".png")) pages.Add(t); }
                for (int i = 0; i < atlas.materials.Length && i < pages.Count; i++)
                {
                    string path = Folder + "/" + pages[i];
                    var importer = AssetImporter.GetAtPath(path) as TextureImporter;
                    if (importer && (importer.textureShape != TextureImporterShape.Texture2D || importer.npotScale != TextureImporterNPOTScale.None || importer.alphaIsTransparency || importer.mipmapEnabled || importer.maxTextureSize < 4096 || importer.textureCompression != TextureImporterCompression.Uncompressed))
                    {
                        // 그림이 평면(2D)이 아닌 큐브맵으로 잘못 가져와져 있으면 스파인이 그림을 찾지 못한다.
                        importer.textureShape = TextureImporterShape.Texture2D;
                        importer.npotScale = TextureImporterNPOTScale.None; // 원본 크기(3072x3072) 그대로 유지
                        // 스파인 권장 설정: 미리 곱한 알파(pma) 그림이라 알파 보정을 끄고, 원본 크기를 유지한다.
                        importer.textureType = TextureImporterType.Default;
                        importer.alphaIsTransparency = false; importer.mipmapEnabled = false; importer.maxTextureSize = 4096;
                        importer.textureCompression = TextureImporterCompression.Uncompressed; importer.wrapMode = TextureWrapMode.Clamp;
                        importer.SaveAndReimport();
                    }
                    var texture = AssetDatabase.LoadAssetAtPath<Texture2D>(path);
                    var material = atlas.materials[i];
                    if (!texture || !material) { Error("텍스처 또는 머티리얼 없음: " + path); continue; }
                    if (material.mainTexture != texture) { material.mainTexture = texture; EditorUtility.SetDirty(material); changed = true; Log("머티리얼에 텍스처 연결: " + pages[i]); }
                    // atlas가 pma:true(미리 곱한 알파)로 뽑혔으면 머티리얼도 같은 방식으로 읽어야 한다.
                    // 머티리얼이 Straight Alpha로 설정돼 있으면 테두리가 검게/뿌옇게 보이므로 여기서 맞춰 준다.
                    if (pma && material.HasProperty("_StraightAlphaInput") && material.GetFloat("_StraightAlphaInput") != 0)
                    {
                        material.SetFloat("_StraightAlphaInput", 0); material.DisableKeyword("_STRAIGHT_ALPHA_INPUT");
                        EditorUtility.SetDirty(material); changed = true; Log("머티리얼을 PMA(미리 곱한 알파) 방식으로 맞춤: " + material.name);
                    }
                }
                if (changed) atlas.Clear();
            }
            if (changed) { data.Clear(); AssetDatabase.SaveAssets(); }
        }

        static SkeletonDataAsset FindData()
        {
            foreach (string guid in AssetDatabase.FindAssets("t:SkeletonDataAsset", new[] { Folder }))
            {
                var asset = AssetDatabase.LoadAssetAtPath<SkeletonDataAsset>(AssetDatabase.GUIDToAssetPath(guid));
                if (asset) return asset;
            }
            return null;
        }
    }
}
