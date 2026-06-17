using System;
using System.Collections.Generic;
using UnityEngine;

namespace Hanok.UI
{
    /// <summary>
    /// 페이즈별 인트로 텍스트(제목+본문) 데이터.
    /// Hanok/Phase Intro Data 자산을 만들어 PhaseIntroController.data에 연결.
    /// </summary>
    [CreateAssetMenu(fileName = "PhaseIntroData", menuName = "Hanok/Phase Intro Data", order = 0)]
    public class PhaseIntroData : ScriptableObject
    {
        [Serializable]
        public class Entry
        {
            [Tooltip("어느 ScenarioPhase에 매칭할지.")]
            public ScenarioManager.ScenarioPhase phase;
            [Tooltip("제목 — 예: '제1장: 기단 쌓기'. (PhaseIntroPanel + InteractionGuidePanel 상단 타이틀에서 공유)")]
            public string title;
            [TextArea(2, 5)]
            [Tooltip("인트로 패널 본문 (큰 안내) — 페이즈 행동 안내.")]
            public string body;
            [Tooltip("이 페이즈에서 인트로 띄우지 않음 (자동 페이즈/짧은 페이즈 등).")]
            public bool skip;

            [Header("── 인터랙션 가이드 (좌상 박스) ──")]
            [Tooltip("좌상 가이드 박스의 헤더 칩 (예: '기단', '기둥').")]
            public string guideHeaderChip;
            [TextArea(2, 4)]
            [Tooltip("좌상 가이드 박스 본문 (예: '지면의 습기 차단과 건물의 하중 지탱을 위해 / 땅 위에 돌을 쌓아 올린 한옥의 기초 구조').")]
            public string guideBody;
            [Tooltip("우상 액션 버튼 라벨 (예: '기단 모션 설명'). 비워두면 헤더+' 모션 설명'으로 자동 생성.")]
            public string guideActionLabel;
            [Tooltip("이 페이즈에서 인터랙션 가이드 띄우지 않음.")]
            public bool skipGuide;
            [Tooltip("이 페이즈에서 좌상 가이드 박스(헤더칩+본문)만 숨김. 타이틀/액션 버튼은 유지. (skipGuide=패널 전체 끔과 다름)")]
            public bool hideGuideBox;
            [Tooltip("이 페이즈에서 가이드 박스를 기본 위치에서 이만큼(px) 이동. 작업 부재와 안 겹치게 페이즈별로 조정. (0,0)이면 기본 위치 그대로.")]
            public Vector2 guideBoxOffset;
            [Tooltip("이 페이즈에서 우상 액션 버튼(말풍선)을 기본 위치에서 이만큼(px) 이동. (0,0)이면 기본 위치.")]
            public Vector2 actionButtonOffset;

            [Header("── PNG 스프라이트 (Figma export) ──")]
            [Tooltip("인트로 패널 통 PNG (제목+본문+동양프레임 다 포함). 셋되면 텍스트 컴포넌트 무시.")]
            public Sprite introSprite;
            [Tooltip("Optional multiplier for introSprite size. Use 1 for native size.")]
            public float introSpriteScale = 1f;
            [Tooltip("인터랙션 가이드 패널 상단 타이틀 PNG (예: '제1장: 기단 쌓기'). 셋되면 가이드 패널 TitleText 대신 표시.")]
            public Sprite guideTitleSprite;
            [Tooltip("가이드 박스 PNG (헤더칩+본문+화살표 다 포함).")]
            public Sprite guideSprite;
            [Tooltip("가이드 박스 배경 PNG (예: 베이지 박스 Rectangle). 비우면 기본 박스 배경 유지. 페이즈별로 다른 박스 가능.")]
            public Sprite guideBoxBgSprite;
            [Tooltip("가이드 박스→작업 부재를 잇는 점선 연결선 PNG (예: 기둥 Group 69). 비우면 연결선 없음. 위치는 씬의 GuideConnector에 고정.")]
            public Sprite connectorSprite;
            [Tooltip("액션 버튼 PNG (말풍선+라벨 다 포함).")]
            public Sprite actionSprite;
            [Tooltip("액션 버튼 말풍선 배경 PNG (예: 밝은 베이지 말풍선). 비우면 기본 말풍선 유지. 페이즈별로 다른 말풍선 가능.")]
            public Sprite actionBubbleSprite;
        }

        public List<Entry> entries = new List<Entry>();

        public Entry Find(ScenarioManager.ScenarioPhase phase)
        {
            foreach (var e in entries)
                if (e != null && e.phase == phase) return e;
            return null;
        }

#if UNITY_EDITOR
        [ContextMenu("한옥 페이즈 기본 텍스트로 채우기")]
        private void FillDefaultHanokEntries()
        {
            // 기획 노트 기반 기본 문구 — 사용자가 인스펙터에서 자유롭게 수정.
            var defaults = new (ScenarioManager.ScenarioPhase phase, string title, string body, bool skip, string chip, string guideBody)[]
            {
                (ScenarioManager.ScenarioPhase.Prologue,        "프롤로그",                    "한옥 짓기 여정에 오신 것을 환영합니다.", true,  "",       ""),
                (ScenarioManager.ScenarioPhase.Intro,           "시작하기",                    "양손을 화면에 비춰주세요.", true,  "",       ""),
                (ScenarioManager.ScenarioPhase.Adaptation,      "제1장: 기단 쌓기",            "기단은 집을 땅에서 띄워 습기를 막아주는 구조입니다.\n기단을 적절한 높이로 올려보세요.", false, "기단",   "지면의 습기 차단과 건물의 하중 지탱을 위해\n땅 위에 돌을 쌓아 올린 한옥의 기초 구조"),
                (ScenarioManager.ScenarioPhase.MaterialSelect,  "제2장: 목재 선택",            "한옥의 뼈대가 될 목재를 골라보세요.", false, "목재",   "한옥의 뼈대를 이루는 목재를 선택합니다.\n각 목재마다 결과 강도가 다릅니다."),
                (ScenarioManager.ScenarioPhase.Floor,           "제3장: 기둥 배치",            "기둥을 엄지와 검지로 잡고 길이를 조절한 뒤 망치로 고정하세요.", false, "기둥",   "한옥의 무게를 지탱하는 수직 부재\n핀치로 잡고 상하로 움직여 길이를 조절"),
                (ScenarioManager.ScenarioPhase.Pillar,          "제4장: 보아지 결구",          "보아지를 끼워 기둥과 보를 잇습니다.", false, "보아지", "기둥과 보를 연결해 하중을 분산시키는 부재"),
                (ScenarioManager.ScenarioPhase.Bracket,         "제5장: 창방 체결",            "창방을 끼워 기둥 사이를 연결하세요.", false, "창방",   "기둥 사이를 가로로 연결하여\n구조를 안정시키는 수평 부재"),
                (ScenarioManager.ScenarioPhase.Roof,            "제6장: 주두 결합",            "주두의 방향을 맞추면 자동으로 끼워집니다.", false, "주두",   "기둥 위에 얹어 보를 받치는 부재\n네 방향 중 알맞은 방향으로 회전"),
                (ScenarioManager.ScenarioPhase.UpperFrame,      "제7장: 상부 가구 조립",        "장여·소로·도리·동자주·종보·중도리가 차례로 쌓입니다.", true,  "상부 가구", ""),
                (ScenarioManager.ScenarioPhase.Nabijang,        "제8장: 나비장",                "나비가 날아와 한옥을 축복합니다.", false, "나비장", "두 부재를 연결해 갈라짐을 막는 나비 모양 부재"),
                (ScenarioManager.ScenarioPhase.Marudori,        "제9장: 마루도리·상량식",      "박수를 쳐서 흔들리는 마루도리를 정확한 위치에 멈춰주세요.", false, "마루도리", "지붕 가장 높은 곳에 놓이는 마지막 부재\n상량식의 주인공이 되는 가장 중요한 도리"),
                (ScenarioManager.ScenarioPhase.Rafter,          "제10장: 서까래·추녀",         "왼쪽에서 오른쪽으로 손을 쓸어 서까래를 깔고, 이어서 추녀와 처마가 올라갑니다.", false, "서까래", "지붕의 경사를 이루는 비스듬한 부재\n서까래 위로 산자(흙) → 기와가 올려짐"),
                (ScenarioManager.ScenarioPhase.MaruTile,        "제11장: 마루기와 마감",        "가장자리 기와를 망치로 톡톡 깨서 크기에 맞게 끼워보세요.", false, "마루기와", "지붕 마루에 올리는 특수 기와\n끝 부분은 망치로 다듬어 크기를 맞춤"),
                (ScenarioManager.ScenarioPhase.TilePlace,       "제12장: 기와 잇기",            "자동 망치가 지붕 전체에 기와를 잇습니다.", true,  "기와",   ""),
                (ScenarioManager.ScenarioPhase.SumaksaeSelect,  "제13장: 수막새 선택",          "처마 끝을 장식할 수막새 문양을 골라보세요.", false, "수막새", "처마 끝 기와의 마구리를 막는 둥근 기와\n문양에 집안의 소망을 담음"),
                (ScenarioManager.ScenarioPhase.Wall,            "제14장: 벽 미장",              "황토를 손으로 발라 벽을 마감하세요.", false, "미장",   "흙·짚·물을 섞은 황토로 벽을 발라\n단열과 습도 조절을 책임지는 마감 공정"),
                (ScenarioManager.ScenarioPhase.LayerBuild,      "제15장: 한옥 완성",            "완성된 한옥을 둘러봅니다.", true,  "",       ""),
                (ScenarioManager.ScenarioPhase.BorrowedScenery, "차경(借景)",                   "사계절의 아름다움이 한옥에 깃듭니다.", false, "차경",   "주변 풍경을 한옥의 일부처럼 빌려와\n자연과 어우러진 풍경을 연출하는 미학"),
                (ScenarioManager.ScenarioPhase.Ending,          "엔딩",                          "당신의 한옥이 완성되었습니다.", true,  "",       ""),
                (ScenarioManager.ScenarioPhase.Review,          "방명록",                        "오늘의 여정을 기록해 주세요.", true,  "",       ""),
            };

            entries.Clear();
            foreach (var d in defaults)
                entries.Add(new Entry
                {
                    phase = d.phase, title = d.title, body = d.body, skip = d.skip,
                    guideHeaderChip = d.chip, guideBody = d.guideBody,
                    guideActionLabel = "", // 비어두면 controller가 chip + " 모션 설명"로 자동 생성
                    skipGuide = string.IsNullOrWhiteSpace(d.chip) || string.IsNullOrWhiteSpace(d.guideBody),
                });

            UnityEditor.EditorUtility.SetDirty(this);
            Debug.Log($"[PhaseIntroData] {entries.Count}개 페이즈 기본 텍스트 채움 (인스펙터에서 자유롭게 수정 가능).");
        }
#endif
    }
}
