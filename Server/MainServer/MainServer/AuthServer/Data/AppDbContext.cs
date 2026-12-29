using MainServer.AuthServer.Entities;
using MainServer.CharacterServer.Entities;
using Microsoft.EntityFrameworkCore;

namespace MainServer.AuthServer.Data
{
    public class AppDbContext : DbContext
    {
        public AppDbContext(DbContextOptions<AppDbContext> _options) : base(_options) { }

        public DbSet<User> Users => Set<User>();
        public DbSet<RefreshToken> RefreshTokens => Set<RefreshToken>();
        public DbSet<Character> Characters => Set<Character>();
        public DbSet<CharacterSlot> CharacterSlots => Set<CharacterSlot>();
        public DbSet<CharacterItem> CharacterItems => Set<CharacterItem>();
        public DbSet<KillRewardReceipt> KillRewardReceipts => Set<KillRewardReceipt>();
        public DbSet<CharacterSkill> CharacterSkills => Set<CharacterSkill>();
        public DbSet<CharacterQuest> CharacterQuests => Set<CharacterQuest>();

        protected override void OnModelCreating(ModelBuilder _modelBuilder)
        {
            _modelBuilder.Entity<User>(entity =>
            {
                entity.ToTable("users");
                entity.HasIndex(u => u.Username).IsUnique();
            });

            _modelBuilder.Entity<RefreshToken>(entity =>
            {
                entity.ToTable("refresh_tokens");
                entity.HasIndex(rt => rt.Token).IsUnique();
                entity.HasOne(rt => rt.User)
                      .WithMany()
                      .HasForeignKey(rt => rt.UserId)
                      .OnDelete(DeleteBehavior.Cascade);
            });

            _modelBuilder.Entity<Character>(entity =>
            {
                entity.ToTable("characters");
                entity.HasIndex(c => c.UserId); // 계정당 여러 캐릭터 허용(개수 제한은 CharacterSlot.MaxSlotCount가 담당), 조회 성능을 위한 비유니크 인덱스만 유지
                entity.HasOne(c => c.User)
                      .WithMany(u => u.Characters)
                      .HasForeignKey(c => c.UserId)
                      .OnDelete(DeleteBehavior.Cascade);
            });

            _modelBuilder.Entity<CharacterSlot>(entity =>
            {
                entity.ToTable("character_slots");
                entity.HasKey(cs => cs.UserId);
                entity.HasOne(cs => cs.User)
                      .WithOne(u => u.CharacterSlot)
                      .HasForeignKey<CharacterSlot>(cs => cs.UserId)
                      .OnDelete(DeleteBehavior.Cascade);
            });

            _modelBuilder.Entity<CharacterItem>(entity =>
            {
                entity.ToTable("character_items");
                // 캐릭터당 같은 ItemId를 한 행으로만 유지(스택형 인벤토리) - 처치 보상 적용 시
                // 이 인덱스로 기존 행을 찾아 수량만 증가시키고, 없으면 새로 만든다.
                entity.HasIndex(ci => new { ci.CharacterId, ci.ItemId }).IsUnique();
                // 캐릭터당 슬롯 하나에는 하나의 스택만 장착 가능(EquipSlot이 null인 행은 여러 개 있어도
                // MySQL/MariaDB가 NULL을 서로 다른 값으로 취급해 유니크 제약에 걸리지 않는다).
                entity.HasIndex(ci => new { ci.CharacterId, ci.EquipSlot }).IsUnique();
                entity.HasOne(ci => ci.Character)
                      .WithMany()
                      .HasForeignKey(ci => ci.CharacterId)
                      .OnDelete(DeleteBehavior.Cascade);
            });

            _modelBuilder.Entity<KillRewardReceipt>(entity =>
            {
                entity.ToTable("kill_reward_receipts");
                // Id(보상 id)가 기본 키라, 같은 보상이 동시에 두 번 들어와도(재시도가 앞선 요청과 겹침) 하나만 저장된다.
                entity.Property(r => r.Id).ValueGeneratedNever();
                entity.HasOne(r => r.Character)
                      .WithMany()
                      .HasForeignKey(r => r.CharacterId)
                      .OnDelete(DeleteBehavior.Cascade);
            });

            _modelBuilder.Entity<CharacterQuest>(entity =>
            {
                entity.ToTable("character_quests");
                entity.HasKey(q => new { q.CharacterId, q.QuestId });
                entity.Property(q => q.QuestId).HasMaxLength(64);
                entity.Property(q => q.Progress).HasMaxLength(100);
                entity.HasOne(q => q.Character)
                      .WithMany()
                      .HasForeignKey(q => q.CharacterId)
                      .OnDelete(DeleteBehavior.Cascade);
            });

            _modelBuilder.Entity<CharacterSkill>(entity =>
            {
                entity.ToTable("character_skills");
                entity.Property(cs => cs.SkillId).HasMaxLength(64);
                // 캐릭터당 노드 하나는 한 행이다.
                entity.HasIndex(cs => new { cs.CharacterId, cs.SkillId }).IsUnique();
                // 핫바 칸 하나에는 스킬 하나만(HotbarSlot이 null인 행은 MySQL이 서로 다른 값으로 취급해 여러 개 있어도 된다).
                entity.HasIndex(cs => new { cs.CharacterId, cs.HotbarSlot }).IsUnique();
                entity.HasOne(cs => cs.Character)
                      .WithMany()
                      .HasForeignKey(cs => cs.CharacterId)
                      .OnDelete(DeleteBehavior.Cascade);
            });
        }
    }
}