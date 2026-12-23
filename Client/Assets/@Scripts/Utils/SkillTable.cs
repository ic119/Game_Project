namespace Incheol.Utils
{
    // 서버(GameServer/Skills/SkillDefinitions.json)의 액티브 스킬 중 클라이언트가 알아야 하는 값(어떤 슬롯이 몇 레벨에 열리는지, 마나/쿨다운/시전 시간,
    // 어떤 모션을 재생하는지, 이펙트를 어디에 언제 터뜨릴지 알려 주는 범위 형태/타격 시각)의 복제본이다. 판정(범위 안에 누가 있는지/피해)은 서버가
    // 권위로 하므로 Area는 순수한 연출용이다. 값이 서버와 어긋나면 클라이언트가 서버가 거부할 요청을 보내거나 모션 길이/이펙트 위치가 맞지 않게 되므로,
    // GameServer.Tests의 SkillTableParityTests가 JSON과 같은 값인지 검사한다.
    // 슬롯 키 1~4는 해금 레벨 3/6/9/12다(SlotUnlockLevels). Unity 의존이 없어 서버 테스트 프로젝트가 그대로 링크한다.
    public static class SkillTable
    {
        public const int SlotCount = 4;

        // 서버 GameServer.Skills.SkillShape와 같은 이름/의미.
        public enum AreaShape
        {
            // 시전자 앞쪽으로 Length만큼 뻗는 폭 Width의 직선.
            Line,

            // 시전자 앞 ForwardOffset 지점(0이면 자신)을 중심으로 한 반지름 Radius의 원.
            Circle,

            // 시전자 앞쪽 부채꼴: 반지름 Length, 전체 각도 Angle(도).
            Cone
        }

        // 스킬이 맞히는 범위와 타격 시각. 서버 SkillDefinition의 같은 이름 값과 같다.
        public readonly struct Area
        {
            public Area(AreaShape shape, float length, float width, float radius, float angle, float forwardOffset, float hitDelaySeconds, int hits, float hitIntervalSeconds)
            {
                Shape = shape;
                Length = length;
                Width = width;
                Radius = radius;
                Angle = angle;
                ForwardOffset = forwardOffset;
                HitDelaySeconds = hitDelaySeconds;
                Hits = hits;
                HitIntervalSeconds = hitIntervalSeconds;
            }

            public AreaShape Shape { get; }
            public float Length { get; }
            public float Width { get; }
            public float Radius { get; }
            public float Angle { get; }
            public float ForwardOffset { get; }
            public float HitDelaySeconds { get; }
            public int Hits { get; }
            public float HitIntervalSeconds { get; }

            /// <summary>
            /// 범위의 중심이 시전자 앞쪽으로 얼마나 떨어져 있는지(m). 직선/부채꼴은 길이의 절반, 원은 ForwardOffset이다.
            /// 이펙트를 범위 한가운데에 놓는 기준이다.
            /// </summary>
            public float CenterForwardDistance => Shape == AreaShape.Circle ? ForwardOffset : Length * 0.5f;

            /// <summary>
            /// 이펙트 크기를 범위에 맞출 때 쓰는 기준 길이(m). 직선/부채꼴은 길이, 원은 지름이다.
            /// </summary>
            public float EffectSize => Shape == AreaShape.Circle ? Radius * 2f : Length;
        }

        public readonly struct Entry
        {
            public Entry(int weaponIndex, int slot, string id, string name, int unlockLevel, int manaCost, float cooldownSeconds, float castLockSeconds, int animatorSkillIndex, Area area, string vfxFallbackId = "")
            {
                VfxFallbackId = vfxFallbackId;
                WeaponIndex = weaponIndex;
                Slot = slot;
                Id = id;
                Name = name;
                UnlockLevel = unlockLevel;
                ManaCost = manaCost;
                CooldownSeconds = cooldownSeconds;
                CastLockSeconds = castLockSeconds;
                AnimatorSkillIndex = animatorSkillIndex;
                Area = area;
            }

            // WeaponType의 정수 값(None 0, OneHanded 1, TwoHanded 2, Wand 4, Spear 5).
            public int WeaponIndex { get; }
            public int Slot { get; }
            public string Id { get; }
            public string Name { get; }
            public int UnlockLevel { get; }
            public int ManaCost { get; }
            public float CooldownSeconds { get; }

            // 시전 모션 동안 이동/공격/다른 스킬이 잠기는 시간. 서버 CastLockSeconds와 같다.
            public float CastLockSeconds { get; }

            // Attack Layer의 SkillIndex 파라미터 값. 이 값으로 해당 스킬 모션 상태로 전환한다(0 = 스킬 없음).
            public int AnimatorSkillIndex { get; }

            // 범위 형태와 타격 시각(이펙트 배치용).
            public Area Area { get; }

            // 이 스킬 전용 이펙트가 SkillVfxDatabaseSO에 아직 없을 때 대신 쓰는 스킬 id(같은 범위 형태의 기존 스킬). 전용 이펙트가 생기면 비운다.
            public string VfxFallbackId { get; }
        }

        // 슬롯 -> 해금 레벨. 예전 (무기, 슬롯) 경로용이라 단계 7에서 지운다.
        public static readonly int[] SlotUnlockLevels = { 0, 3, 6, 9, 12 };

        private static Area Line(float length, float width, float hitDelay, int hits = 1, float hitInterval = 0f)
            => new Area(AreaShape.Line, length, width, 0f, 0f, 0f, hitDelay, hits, hitInterval);

        private static Area Circle(float radius, float forwardOffset, float hitDelay, int hits = 1, float hitInterval = 0f)
            => new Area(AreaShape.Circle, 0f, 0f, radius, 0f, forwardOffset, hitDelay, hits, hitInterval);

        private static Area Cone(float length, float angle, float hitDelay, int hits = 1, float hitInterval = 0f)
            => new Area(AreaShape.Cone, length, 0f, 0f, angle, 0f, hitDelay, hits, hitInterval);

        private static readonly Entry[] Entries =
        {
            // 한손검. SkillIndex 1(SwordPierce)/4(Wheelwind)는 기존 상태를 그대로 쓰고, 5/6은 도약 내려찍기/검기 참격으로 새로 추가했다.
            new Entry(1, 1, "ohs_pierce", "스위프트 피어스", 3, 8, 5f, 0.6f, 1, Line(3.5f, 1.2f, 0.3f)),
            new Entry(1, 2, "ohs_whirlwind", "블레이드 사이클론", 6, 13, 8f, 0.7f, 4, Circle(2.5f, 0f, 0.3f)),
            new Entry(1, 3, "ohs_leap_slam", "스카이폴 스트라이크", 9, 18, 12f, 0.95f, 5, Circle(2.5f, 3f, 0.5f)),
            new Entry(1, 4, "ohs_sword_wave", "스텔라 엣지", 12, 25, 20f, 0.8f, 6, Line(6f, 1.5f, 0.45f)),

            // 한손검 신규 10개(스킬 트리 노드, 슬롯/해금 레벨 없음 = 0). 모션은 같은 모양의 기존 SkillIndex 상태를 재사용하고, 이펙트는 전용 이펙트가 생길 때까지
            // 같은 범위 형태의 기존 스킬 것을 쓴다(vfxFallbackId).
            new Entry(1, 0, "ohs_twin_slash", "트윈 슬래시", 0, 6, 4f, 0.5f, 1, Cone(2.8f, 90f, 0.2f, hits: 2, hitInterval: 0.15f), "ths_smash"),
            new Entry(1, 0, "ohs_crescent_cut", "크레센트 컷", 0, 7, 4.5f, 0.4f, 4, Circle(2f, 0f, 0.25f), "ohs_whirlwind"),
            new Entry(1, 0, "ohs_trinity_flurry", "트리니티 플러리", 0, 11, 7f, 0.75f, 1, Cone(3.2f, 100f, 0.2f, hits: 3, hitInterval: 0.18f), "ths_smash"),
            new Entry(1, 0, "ohs_shadow_ambush", "섀도 앰부시", 0, 11, 7f, 0.75f, 1, Line(3f, 0.9f, 0.6f), "ohs_pierce"),
            new Entry(1, 0, "ohs_shock_breaker", "쇼크 브레이커", 0, 14, 9f, 0.95f, 5, Circle(1.6f, 2.5f, 0.8f), "ohs_leap_slam"),
            new Entry(1, 0, "ohs_triple_sting", "트리플 스팅", 0, 16, 11f, 0.7f, 1, Line(3.5f, 1f, 0.2f, hits: 3, hitInterval: 0.15f), "ohs_pierce"),
            new Entry(1, 0, "ohs_moonlight_wave", "문라이트 웨이브", 0, 18, 12f, 0.7f, 6, Line(8f, 1.4f, 0.3f), "ohs_sword_wave"),
            new Entry(1, 0, "ohs_petal_storm", "페탈 스톰", 0, 20, 13f, 0.7f, 4, Circle(3.4f, 0f, 0.25f), "ohs_whirlwind"),
            new Entry(1, 0, "ohs_rose_tempest", "로즈 템페스트", 0, 23, 18f, 1.5f, 4, Circle(2.6f, 0f, 0.2f, hits: 5, hitInterval: 0.3f), "ths_great_spin"),
            new Entry(1, 0, "ohs_excalibur", "엑스칼리버", 0, 20, 16f, 1.15f, 6, Line(3.6f, 1f, 1.0f), "ohs_sword_wave"),

            // 양손검. 모션 상태는 한손검과 같은 SkillIndex를 쓰고, 애니메이터의 무기별 블렌드 트리(WeaponIndex)가 양손검 클립을 고른다.
            new Entry(2, 1, "ths_smash", "타이탄 스매시", 3, 10, 6f, 0.55f, 1, Cone(2.5f, 120f, 0.25f)),
            new Entry(2, 2, "ths_great_spin", "워윈드 스핀", 6, 14, 9f, 0.55f, 4, Circle(3f, 0f, 0.4f)),
            new Entry(2, 3, "ths_earth_cleave", "레이라인 클리브", 9, 20, 13f, 1.15f, 5, Line(5f, 2f, 0.8f)),
            new Entry(2, 4, "ths_fury_strike", "버서커 레이지", 12, 27, 22f, 1.05f, 6, Circle(4f, 3f, 1.0f)),

            // 양손검 신규 10개(스킬 트리 노드, 슬롯/해금 레벨 없음 = 0). 이펙트는 전용 이펙트가 생길 때까지 같은 범위 형태의 기존 양손검 스킬 것을 쓴다(vfxFallbackId).
            new Entry(2, 0, "ths_earth_shock", "어스 쇼크", 0, 9, 5.5f, 0.75f, 5, Circle(1.4f, 1.8f, 0.6f), "ths_fury_strike"),
            new Entry(2, 0, "ths_howling_sweep", "하울링 스윕", 0, 7, 4.5f, 0.4f, 1, Cone(2.6f, 140f, 0.25f), "ths_smash"),
            new Entry(2, 0, "ths_rock_crusher", "락 크러셔", 0, 14, 9f, 0.85f, 5, Circle(1.8f, 2f, 0.7f), "ths_fury_strike"),
            new Entry(2, 0, "ths_gravity_seal", "그래비티 시일", 0, 16, 10f, 0.95f, 5, Circle(2.4f, 3f, 0.8f), "ths_fury_strike"),
            new Entry(2, 0, "ths_double_crush", "더블 크러시", 0, 13, 8f, 0.65f, 1, Cone(3f, 80f, 0.2f, hits: 2, hitInterval: 0.3f), "ths_smash"),
            new Entry(2, 0, "ths_ground_roar", "그라운드 로어", 0, 20, 13f, 0.7f, 6, Line(7f, 2f, 0.3f), "ths_earth_cleave"),
            new Entry(2, 0, "ths_iron_vortex", "아이언 보텍스", 0, 21, 14f, 1.5f, 4, Circle(2.8f, 0f, 0.3f, hits: 4, hitInterval: 0.35f), "ths_great_spin"),
            new Entry(2, 0, "ths_mountain_press", "마운틴 프레스", 0, 18, 12f, 1.05f, 5, Circle(1.2f, 2f, 0.9f), "ths_fury_strike"),
            new Entry(2, 0, "ths_judgment_guillotine", "저지먼트 기요틴", 0, 28, 22f, 1.2f, 6, Line(3.2f, 0.9f, 0.9f), "ths_earth_cleave"),
            new Entry(2, 0, "ths_cataclysm", "카타클리즘", 0, 30, 24f, 1.35f, 4, Circle(5f, 0f, 1.2f), "ths_great_spin"),

            // 완드. 4번(메테오)만 전용 긴 시전 상태(MeteorCast, SkillIndex 7)를 쓴다.
            new Entry(4, 1, "wand_fireball", "파이어볼", 3, 8, 5f, 0.6f, 1, Line(6f, 1f, 0.3f)),
            new Entry(4, 2, "wand_frost_nova", "프로스트 노바", 6, 13, 8f, 0.7f, 4, Circle(3f, 0f, 0.2f)),
            new Entry(4, 3, "wand_lightning", "디바인 라이트닝", 9, 18, 12f, 1.35f, 5, Circle(2.5f, 6f, 1.0f)),
            new Entry(4, 4, "wand_meteor", "메테오 스트라이크", 12, 27, 22f, 1.45f, 7, Circle(4f, 7f, 1.4f)),

            // 불꽃 갈래 신규 10개(스킬 트리 노드, 슬롯/해금 레벨 없음 = 0). 이펙트는 전용 이펙트가 생길 때까지 기존 완드 스킬 것을 쓴다(vfxFallbackId).
            new Entry(4, 0, "wand_flame_arrow", "플레임 애로우", 0, 6, 4f, 0.5f, 1, Line(6f, 0.8f, 0.2f, hits: 2, hitInterval: 0.15f), "wand_fireball"),
            new Entry(4, 0, "wand_inferno_burst", "인페르노 버스트", 0, 8, 5f, 0.75f, 5, Circle(1.5f, 2.5f, 0.6f), "wand_lightning"),
            new Entry(4, 0, "wand_volcanic_shell", "볼케닉 셸", 0, 16, 10f, 1f, 5, Circle(2.2f, 4f, 0.9f), "wand_meteor"),
            new Entry(4, 0, "wand_firebird_swarm", "파이어버드 스웜", 0, 13, 8f, 0.5f, 1, Line(7f, 1.2f, 0.3f), "wand_fireball"),
            new Entry(4, 0, "wand_flame_wave", "플레임 웨이브", 0, 13, 8f, 0.5f, 1, Cone(4.5f, 120f, 0.25f), "ths_smash"),
            new Entry(4, 0, "wand_blaze_barrage", "블레이즈 배라지", 0, 16, 11f, 0.95f, 5, Circle(1.6f, 4f, 0.2f, hits: 3, hitInterval: 0.3f), "wand_lightning"),
            new Entry(4, 0, "wand_hellfire_pillar", "헬파이어 필라", 0, 20, 13f, 1.65f, 5, Circle(1.8f, 3f, 0.3f, hits: 4, hitInterval: 0.4f), "wand_lightning"),
            new Entry(4, 0, "wand_solar_flare", "솔라 플레어", 0, 20, 13f, 0.7f, 4, Circle(4f, 0f, 0.25f), "wand_frost_nova"),
            new Entry(4, 0, "wand_firestorm", "파이어스톰", 0, 27, 22f, 2.1f, 5, Circle(3f, 3f, 0.3f, hits: 6, hitInterval: 0.35f), "wand_meteor"),
            new Entry(4, 0, "wand_phoenix_rising", "피닉스 라이징", 0, 25, 20f, 0.9f, 6, Line(9f, 2.4f, 0.3f), "wand_fireball"),

            // 얼음 갈래 신규 12개(스킬 트리 노드, 슬롯/해금 레벨 없음 = 0). 이펙트는 전용 이펙트가 생길 때까지 같은 범위 형태의 기존 스킬 것을 쓴다(vfxFallbackId).
            new Entry(4, 0, "wand_frost_flake", "프로스트 플레이크", 0, 6, 4f, 0.5f, 1, Cone(4f, 60f, 0.2f, hits: 2, hitInterval: 0.12f), "ths_smash"),
            new Entry(4, 0, "wand_chilling_wave", "칠링 웨이브", 0, 8, 5f, 0.4f, 4, Circle(2.2f, 0f, 0.25f), "wand_frost_nova"),
            new Entry(4, 0, "wand_winter_breath", "윈터 브레스", 0, 13, 8f, 0.65f, 1, Cone(5f, 70f, 0.25f, hits: 3, hitInterval: 0.12f), "ths_smash"),
            new Entry(4, 0, "wand_glacial_lance", "글레이셜 랜스", 0, 13, 8f, 0.75f, 1, Line(6f, 0.9f, 0.6f), "wand_fireball"),
            new Entry(4, 0, "wand_frost_burst", "프로스트 버스트", 0, 14, 9f, 0.95f, 5, Circle(2f, 3.5f, 0.8f), "wand_lightning"),
            new Entry(4, 0, "wand_eternal_pillar", "이터널 필라", 0, 18, 12f, 1.15f, 5, Circle(2.2f, 4f, 1f), "wand_lightning"),
            new Entry(4, 0, "wand_icicle_rain", "아이시클 레인", 0, 21, 14f, 1.85f, 5, Circle(2.6f, 5f, 0.3f, hits: 5, hitInterval: 0.35f), "wand_lightning"),
            new Entry(4, 0, "wand_glacial_barrage", "글레이셜 배라지", 0, 16, 11f, 0.7f, 1, Line(7f, 0.9f, 0.2f, hits: 3, hitInterval: 0.15f), "wand_fireball"),
            new Entry(4, 0, "wand_frostorm", "프로스트스톰", 0, 18, 12f, 0.7f, 1, Cone(5f, 150f, 0.25f), "ths_smash"),
            new Entry(4, 0, "wand_blizzard", "블리자드", 0, 30, 24f, 2.45f, 5, Circle(3.4f, 5f, 0.3f, hits: 6, hitInterval: 0.4f), "wand_meteor"),
            new Entry(4, 0, "wand_absolute_zero", "앱솔루트 제로", 0, 30, 24f, 1.3f, 4, Circle(5f, 0f, 1.1f), "wand_frost_nova"),
            new Entry(4, 0, "wand_frost_dragon_breath", "프로스트 드래곤 브레스", 0, 25, 20f, 0.9f, 6, Line(10f, 2f, 0.3f), "wand_fireball"),

            // 바람 갈래 신규 14개(스킬 트리 노드, 슬롯/해금 레벨 없음 = 0). 이펙트는 전용 이펙트가 생길 때까지 같은 범위 형태의 기존 스킬 것을 쓴다(vfxFallbackId).
            new Entry(4, 0, "wand_wind_blade", "윈드 블레이드", 0, 6, 3.5f, 0.45f, 1, Line(5f, 0.9f, 0.3f), "wand_fireball"),
            new Entry(4, 0, "wand_dual_wind_cut", "듀얼 윈드 컷", 0, 6, 4f, 0.5f, 1, Line(5f, 1f, 0.2f, hits: 2, hitInterval: 0.12f), "wand_fireball"),
            new Entry(4, 0, "wand_sylph_waltz", "실프의 왈츠", 0, 6, 4f, 0.4f, 4, Circle(2f, 0f, 0.25f), "wand_frost_nova"),
            new Entry(4, 0, "wand_gust", "가스트", 0, 11, 7f, 0.5f, 4, Circle(2.6f, 0f, 0.25f), "wand_frost_nova"),
            new Entry(4, 0, "wand_air_piercer", "에어 피어서", 0, 10, 6f, 0.5f, 1, Line(7f, 1f, 0.3f), "wand_fireball"),
            new Entry(4, 0, "wand_fairy_veil", "페어리 베일", 0, 11, 7f, 0.55f, 1, Cone(4.5f, 100f, 0.2f, hits: 2, hitInterval: 0.2f), "ths_smash"),
            new Entry(4, 0, "wand_air_burst", "에어 버스트", 0, 14, 9f, 0.95f, 5, Circle(2f, 3.5f, 0.8f), "wand_lightning"),
            new Entry(4, 0, "wand_tornado", "토네이도", 0, 20, 13f, 1.65f, 5, Circle(2.2f, 4f, 0.3f, hits: 5, hitInterval: 0.3f), "wand_lightning"),
            new Entry(4, 0, "wand_storm_eye", "스톰 아이", 0, 18, 12f, 1.15f, 5, Circle(2.4f, 5f, 1f), "wand_lightning"),
            new Entry(4, 0, "wand_gale_lash", "게일 래시", 0, 16, 11f, 0.7f, 1, Line(6f, 1f, 0.2f, hits: 3, hitInterval: 0.15f), "wand_fireball"),
            new Entry(4, 0, "wand_wind_shear", "윈드 시어", 0, 18, 12f, 0.7f, 1, Cone(4.8f, 160f, 0.25f), "ths_smash"),
            new Entry(4, 0, "wand_great_tempest", "그레이트 템페스트", 0, 30, 24f, 2.45f, 5, Circle(3.6f, 5f, 0.3f, hits: 6, hitInterval: 0.4f), "wand_meteor"),
            new Entry(4, 0, "wand_stratos_cut", "스트라토스 컷", 0, 25, 20f, 0.9f, 6, Line(10f, 1.6f, 0.3f), "wand_fireball"),
            new Entry(4, 0, "wand_hurricane_impact", "허리케인 임팩트", 0, 30, 24f, 1.35f, 5, Circle(3f, 6f, 1.2f), "wand_meteor"),

            // 번개 갈래 신규 11개(스킬 트리 노드, 슬롯/해금 레벨 없음 = 0). 이펙트는 전용 이펙트가 생길 때까지 같은 범위 형태의 기존 스킬 것을 쓴다(vfxFallbackId).
            new Entry(4, 0, "wand_spark_shot", "스파크 샷", 0, 6, 3.5f, 0.45f, 1, Line(6f, 0.8f, 0.3f), "wand_fireball"),
            new Entry(4, 0, "wand_twin_spark", "트윈 스파크", 0, 6, 4f, 0.45f, 1, Line(6f, 0.9f, 0.2f, hits: 2, hitInterval: 0.1f), "wand_fireball"),
            new Entry(4, 0, "wand_lightning_bolt", "라이트닝 볼트", 0, 10, 6f, 0.75f, 1, Line(7f, 0.8f, 0.6f), "wand_fireball"),
            new Entry(4, 0, "wand_arc_discharge", "아크 디스차지", 0, 13, 8f, 0.5f, 1, Line(8f, 1f, 0.3f), "wand_fireball"),
            new Entry(4, 0, "wand_surge_wave", "서지 웨이브", 0, 13, 8f, 0.5f, 1, Cone(4f, 130f, 0.25f), "ths_smash"),
            new Entry(4, 0, "wand_chain_lightning", "체인 라이트닝", 0, 15, 10f, 0.8f, 1, Line(8f, 1f, 0.2f, hits: 4, hitInterval: 0.15f), "wand_fireball"),
            new Entry(4, 0, "wand_thunder_pillar", "썬더 필라", 0, 21, 14f, 1.65f, 5, Circle(1.8f, 4f, 0.3f, hits: 4, hitInterval: 0.4f), "wand_lightning"),
            new Entry(4, 0, "wand_overcharge_shot", "오버차지 샷", 0, 18, 12f, 1.05f, 1, Line(8f, 0.8f, 0.9f), "wand_fireball"),
            new Entry(4, 0, "wand_thunderstorm", "썬더스톰", 0, 22, 18f, 1.65f, 5, Circle(3.2f, 6f, 0.3f, hits: 4, hitInterval: 0.45f), "wand_meteor"),
            new Entry(4, 0, "wand_stormlord_hammer", "스톰로드의 해머", 0, 20, 16f, 1.15f, 5, Circle(1f, 6f, 1f), "wand_lightning"),
            new Entry(4, 0, "wand_lightning_stream", "라이트닝 스트림", 0, 25, 20f, 0.9f, 6, Line(10f, 2f, 0.3f), "wand_fireball"),

            // 어둠 갈래 신규 14개(스킬 트리 노드, 슬롯/해금 레벨 없음 = 0). 이펙트는 전용 이펙트가 생길 때까지 같은 범위 형태의 기존 스킬 것을 쓴다(vfxFallbackId).
            new Entry(4, 0, "wand_shadow_bolt", "섀도 볼트", 0, 6, 4f, 0.45f, 1, Line(5f, 0.9f, 0.3f), "wand_fireball"),
            new Entry(4, 0, "wand_shadow_claw", "섀도 클로", 0, 6, 4f, 0.5f, 1, Cone(3.2f, 70f, 0.2f, hits: 2, hitInterval: 0.15f), "ths_smash"),
            new Entry(4, 0, "wand_dark_ripple", "다크 리플", 0, 8, 5f, 0.4f, 4, Circle(2f, 0f, 0.25f), "wand_frost_nova"),
            new Entry(4, 0, "wand_midnight_pulse", "미드나잇 펄스", 0, 13, 8f, 0.5f, 4, Circle(2.6f, 0f, 0.25f), "wand_frost_nova"),
            new Entry(4, 0, "wand_soul_reap", "리퍼의 수확", 0, 13, 8f, 0.7f, 1, Line(4f, 0.9f, 0.5f), "wand_fireball"),
            new Entry(4, 0, "wand_obsidian_spear", "옵시디언 스피어", 0, 13, 8f, 0.5f, 1, Line(7f, 1f, 0.3f), "wand_fireball"),
            new Entry(4, 0, "wand_cursed_orb", "커스드 오브", 0, 16, 10f, 0.95f, 5, Circle(1.8f, 4f, 0.8f), "wand_lightning"),
            new Entry(4, 0, "wand_shadow_fall", "섀도 폴", 0, 18, 12f, 1.15f, 5, Circle(2.2f, 4f, 1f), "wand_lightning"),
            new Entry(4, 0, "wand_soul_rend", "소울 렌드", 0, 16, 11f, 0.75f, 1, Line(5f, 0.9f, 0.2f, hits: 3, hitInterval: 0.2f), "wand_fireball"),
            new Entry(4, 0, "wand_blackout_veil", "블랙아웃 베일", 0, 21, 14f, 1.85f, 4, Circle(3f, 0f, 0.3f, hits: 5, hitInterval: 0.35f), "wand_frost_nova"),
            new Entry(4, 0, "wand_void_rift", "보이드 리프트", 0, 20, 13f, 1.05f, 5, Circle(1.2f, 3f, 0.9f), "wand_lightning"),
            new Entry(4, 0, "wand_void_collapse", "보이드 콜랩스", 0, 30, 24f, 1.35f, 5, Circle(3.2f, 5f, 1.2f), "wand_meteor"),
            new Entry(4, 0, "wand_abyssal_tentacle", "어비설 텐타클", 0, 28, 22f, 2.3f, 5, Circle(1.8f, 3f, 0.3f, hits: 6, hitInterval: 0.4f), "wand_lightning"),
            new Entry(4, 0, "wand_soul_oblivion", "소울 오블리비언", 0, 25, 20f, 1.15f, 1, Line(5f, 1f, 1f), "wand_fireball"),

            // 창.
            new Entry(5, 1, "spear_flurry", "랜서 플러리", 3, 8, 5f, 0.6f, 1, Line(3.5f, 1f, 0.25f, hits: 3, hitInterval: 0.1f)),
            new Entry(5, 2, "spear_charge", "크루세이더 차지", 6, 13, 8f, 0.7f, 4, Line(5f, 1.2f, 0.25f)),
            new Entry(5, 3, "spear_throw", "썬더 재블린", 9, 18, 12f, 1.05f, 5, Line(8f, 1f, 0.45f)),
            new Entry(5, 4, "spear_ascension", "드래곤 어센트", 12, 25, 20f, 0.8f, 6, Line(7f, 2f, 0.45f)),

            // 창 신규 10개(스킬 트리 노드, 슬롯/해금 레벨 없음 = 0). 이펙트는 전용 이펙트가 생길 때까지 기존 창 스킬 것을 쓴다(vfxFallbackId).
            new Entry(5, 0, "spear_quick_jab", "퀵 재브", 0, 6, 3.5f, 0.45f, 1, Line(4f, 0.9f, 0.3f), "spear_flurry"),
            new Entry(5, 0, "spear_shaft_bash", "섀프트 배시", 0, 8, 5f, 0.4f, 1, Line(2.4f, 2.2f, 0.25f), "spear_charge"),
            new Entry(5, 0, "spear_viper_sting", "바이퍼 스팅", 0, 11, 7f, 0.55f, 1, Line(6f, 0.8f, 0.25f), "spear_throw"),
            new Entry(5, 0, "spear_trident_fang", "트라이던트 팽", 0, 13, 8f, 0.55f, 1, Line(4.5f, 1.8f, 0.2f, hits: 2, hitInterval: 0.2f), "spear_flurry"),
            new Entry(5, 0, "spear_sky_piercer", "스카이피어서", 0, 14, 9f, 0.5f, 4, Line(9f, 0.8f, 0.3f), "spear_throw"),
            new Entry(5, 0, "spear_wyvern_dive", "와이번 다이브", 0, 18, 12f, 1.15f, 5, Line(5f, 1.6f, 1f), "spear_ascension"),
            new Entry(5, 0, "spear_constellation_lance", "컨스텔레이션 랜스", 0, 18, 12f, 0.75f, 1, Line(8f, 0.8f, 0.2f, hits: 3, hitInterval: 0.2f), "spear_flurry"),
            new Entry(5, 0, "spear_phalanx_wall", "팔랑크스 월", 0, 20, 13f, 0.7f, 4, Line(3.5f, 4f, 0.25f), "spear_charge"),
            new Entry(5, 0, "spear_rain", "스피어 레인", 0, 25, 20f, 1.55f, 6, Line(7f, 2.6f, 0.35f, hits: 5, hitInterval: 0.3f), "spear_ascension"),
            new Entry(5, 0, "spear_holy_lance", "홀리 랜스", 0, 25, 20f, 1.15f, 5, Line(10f, 0.8f, 1f), "spear_throw"),
        };

        public static System.Collections.Generic.IReadOnlyList<Entry> All => Entries;

        // 예전 (무기, 슬롯) 경로. 슬롯 0은 슬롯 없는 스킬 트리 노드라 여기서 찾지 않는다.
        public static bool TryGet(int weaponIndex, int slot, out Entry entry)
        {
            foreach (Entry candidate in Entries)
            {
                if (slot >= 1 && candidate.WeaponIndex == weaponIndex && candidate.Slot == slot)
                {
                    entry = candidate;
                    return true;
                }
            }

            entry = default;
            return false;
        }

        // 스킬 id로 찾는다. 서버의 시전 결과/다른 플레이어 시전 알림은 스킬 id로 온다.
        public static bool TryGetById(string id, out Entry entry)
        {
            foreach (Entry candidate in Entries)
            {
                if (candidate.Id == id)
                {
                    entry = candidate;
                    return true;
                }
            }

            entry = default;
            return false;
        }

        // 이 무기에 슬롯 스킬이 하나라도 있는지(스킬 UI를 보일지 정하는 데 쓴다).
        public static bool HasSkills(int weaponIndex)
        {
            foreach (Entry candidate in Entries)
            {
                if (candidate.WeaponIndex == weaponIndex)
                {
                    return true;
                }
            }

            return false;
        }
    }
}
