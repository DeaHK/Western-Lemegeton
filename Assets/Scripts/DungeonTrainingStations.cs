using System.Collections.Generic;
using UnityEngine;
using WesternLemegeton.Passives;

namespace WesternLemegeton
{
    public partial class Dungeon
    {
        enum StationKind { Seal, Altar, Copper, Protection }

        sealed class TrainingStation
        {
            public StationKind Kind;
            public PassiveSO Seal;
            public Vector2 LocalPoint;
            public Vector2 World;
            public TextMesh Label;
        }

        readonly List<TrainingStation> trainingStations = new List<TrainingStation>();
        const int CopperGrant = 10000;
        public bool InTrainingRoom => InTrialGallery || InPractice;
        public float TrainingHalfWidth => InTrialGallery ? 21 : 15;

        // 인장은 한 번에 12개(가로 4 × 세로 3)만 진열하고, 바닥 화살표에서 G로 페이지를 넘깁니다.
        const int SealsPerPage = 12;
        int sealPage;
        Transform sealPlates;
        TextMesh sealPageLabel;
        internal int SealPageCount => Mathf.Max(1, Mathf.CeilToInt(PassiveOffers.Seals.Count / (float)SealsPerPage));
        static readonly Vector2 SealPagePoint = new Vector2(-14.03f, -5.9f);
        static Vector2 SealArrowPoint(int direction) => SealPagePoint + Vector2.right * direction * 2.6f;
        int SealPageStep => !InTrialGallery ? 0 : At(SealArrowPoint(-1), 1.4f) ? -1 : At(SealArrowPoint(1), 1.4f) ? 1 : 0;
        public bool AtTrainingInteraction => AtBossSelector || NearbyTrainingStation() != null;

        void BuildTrainingStations(Transform parent, Vector2 center)
        {
            trainingStations.Clear();
            var root = new GameObject("Training stations").transform;
            root.SetParent(parent, false);
            root.position = center;
            // Seal plates exist only in the boss trial gallery. The weapon room (start room) keeps its left side clear.
            if (InTrialGallery)
            {
                sealPageLabel = FloorText(parent, "", SealPagePoint, .17f);
                ShowSealPage(root, center);
            }
            Vector2 first = InTrialGallery ? new Vector2(4.1f,3.6f) : new Vector2(3.5f,-4.6f);
            AddStation(root, center, first, StationKind.Altar);
            AddStation(root, center, first + Vector2.right * 3.65f, StationKind.Copper);
            AddStation(root, center, first + Vector2.right * 7.3f, StationKind.Protection);
        }

        void ShowSealPage(Transform root, Vector2 center)
        {
            if (sealPlates) { sealPlates.gameObject.SetActive(false); sealPlates.SetParent(null); Destroy(sealPlates.gameObject); }
            trainingStations.RemoveAll(station => station.Kind == StationKind.Seal);
            sealPlates = new GameObject("Seal page").transform;
            sealPlates.SetParent(root, false);
            var seals = new List<PassiveSO>(PassiveOffers.Seals);
            seals.Sort((a,b) => a.PassiveID.CompareTo(b.PassiveID));
            sealPage = Mathf.Clamp(sealPage, 0, SealPageCount - 1);
            // 왼쪽 위부터 오른쪽으로 읽는 순서로 놓습니다. 입구에서 전투 포탈로 가는 가운데 길은 비워 둡니다.
            for (int i = 0; i < SealsPerPage && sealPage * SealsPerPage + i < seals.Count; i++)
                AddStation(sealPlates, center, new Vector2(-19.05f + 3.35f * (i % 4), 4.5f - 3.6f * (i / 4)),
                    StationKind.Seal, seals[sealPage * SealsPerPage + i]);
            sealPageLabel.text = $"인장 {sealPage + 1} / {SealPageCount}";
        }

        internal void TurnSealPage(int direction)
        {
            sealPage = (sealPage + direction + SealPageCount) % SealPageCount;
            ShowSealPage(sealPlates.parent, GalleryCenter);
            Tell(sealPageLabel.text);
        }

        static Color SealRim(PassiveRarity rarity) => rarity switch
        {
            PassiveRarity.Legendary => new Color(.86f,.24f,.16f),
            PassiveRarity.Rare => new Color(.55f,.36f,.78f),
            _ => Ink.Gold
        };

        void PositionTrainingStation(TrainingStation station, Vector2 center)
        {
            station.World = InPractice
                ? Rules.OutsideCover(practiceRoom.Placement(station.LocalPoint), .8f)
                : center + station.LocalPoint;
            station.Label.transform.parent.localPosition = station.World - center;
            station.Label.transform.position = PaperWorld.Point(station.World + Vector2.down * 1.10f, .07f);
        }

        void AddStation(Transform root, Vector2 center, Vector2 point, StationKind kind, PassiveSO seal = null)
        {
            var station = new TrainingStation { Kind = kind, Seal = seal, LocalPoint = point };
            trainingStations.Add(station);
            string name = StationName(station);
            var plate = new GameObject(name).transform;
            plate.SetParent(root, false);
            if (seal)
            {
                Ink.Shape("Brass rim", plate, Vector2.zero, Vector2.one * 1.55f, SealRim(seal.Rarity), -80, true);
                Ink.Shape("Enamel", plate, Vector2.zero, Vector2.one * 1.42f, new Color(.15f,.13f,.13f), -79, true);
                Sprite icon = Scene.UI.PassiveIcon(seal);
                if (icon) TrialArt(plate, name, icon, Vector2.zero, Vector2.one * 1.03f, -78, true);
            }
            else
            {
                string key = kind == StationKind.Altar ? "AltarPlate" : kind == StationKind.Copper ? "CopperPlate" : "ShieldPlate";
                TrialArt(plate, name, TrialSprite(key), Vector2.zero, Vector2.one * 1.95f, -79, true);
            }
            Ink.Shape("Nameplate", plate, Vector2.down * 1.10f, new Vector2(2.95f,.72f), new Color(.12f,.09f,.08f,.93f), -78);
            var label = new GameObject("Floor label").AddComponent<TextMesh>();
            label.transform.SetParent(plate,false);
            station.Label = label;
            PositionTrainingStation(station, center);
            label.transform.rotation = Quaternion.Euler(PaperWorld.Pitch,0,0);
            label.font = Scene.UI.Element<UnityEngine.UI.Text>("Location").font;
            label.anchor = TextAnchor.MiddleCenter;
            label.alignment = TextAlignment.Center;
            label.fontSize = 44;
            label.characterSize = .092f;
            label.fontStyle = FontStyle.Bold;
            label.color = new Color(1,.93f,.74f);
            label.text = name;
            var renderer = label.GetComponent<MeshRenderer>();
            renderer.sharedMaterial = label.font.material;
            renderer.sortingOrder = -740;
            float width = renderer.localBounds.size.x;
            if (width > 2.78f) label.transform.localScale = Vector3.one * (2.78f / width);
        }

        string StationName(TrainingStation station)
        {
            switch (station.Kind)
            {
                case StationKind.Seal: return SealEffects.ShortName(station.Seal);
                case StationKind.Altar: return "성흔 강화";
                case StationKind.Copper: return "동전 +10,000";
                default: return Hero.TrainingDamageProtection ? "무적 켜짐" : "무적 꺼짐";
            }
        }

        TrainingStation NearbyTrainingStation()
        {
            if (!InTrainingRoom) return null;
            float best = 1.72f * 1.72f;
            TrainingStation nearest = null;
            foreach (var station in trainingStations)
            {
                float distance = (Pos - station.World).sqrMagnitude;
                if (distance >= best) continue;
                best = distance;
                nearest = station;
            }
            return nearest;
        }

        string StationPrompt(TrainingStation station)
        {
            switch (station.Kind)
            {
                case StationKind.Seal:
                    Passives.TryGetPassive(station.Seal.PassiveID, out var owned);
                    return $"G · {StationName(station)} 획득  ·  보유 {owned?.Stack ?? 0}개{(station.Seal.Stackable ? "" : " (중첩 불가)")}\n<size=16>{station.Seal.DescriptionStringKey}</size>";
                case StationKind.Altar: return "G · 성흔 획득 / 장착 / 강화";
                case StationKind.Copper: return $"G · 구리동전 +10,000  ·  보유 {Wallet.Copper:N0}";
                default: return Hero.TrainingDamageProtection ? "G · 무적 끄기  ·  받는 피해 0" : "G · 무적 켜기  ·  받는 피해 0";
            }
        }

        internal bool UseTrainingStation()
        {
            if (!Running) return false;
            var station = NearbyTrainingStation();
            if (station == null) return false;
            switch (station.Kind)
            {
                case StationKind.Seal:
                    var result = Passives.AcquirePassive(station.Seal, PassiveAcquisitionSource.Debug);
                    Tell(result.Success ? $"{StationName(station)} 획득 · 보유 {result.NewStack}개" : result.Error);
                    break;
                case StationKind.Altar:
                    Stigmas.Room.BeginTrainingVisit();
                    State = RunState.SigilChoice;
                    break;
                case StationKind.Copper:
                    Wallet.Add(CopperGrant);
                    Tell($"구리동전 +10,000 · 보유 {Wallet.Copper:N0}");
                    break;
                case StationKind.Protection:
                    Hero.TrainingDamageProtection = !Hero.TrainingDamageProtection;
                    station.Label.text = StationName(station);
                    Tell(station.Label.text);
                    break;
            }
            return true;
        }
    }
}
