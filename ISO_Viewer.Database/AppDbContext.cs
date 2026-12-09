using ISO_Viewer.Database.Entities;
using Microsoft.EntityFrameworkCore;

namespace ISO_Viewer.Database.Context
{
    public class AppDbContext : DbContext
    {
        public AppDbContext(DbContextOptions<AppDbContext> options) : base(options)
        {
        }

        public DbSet<LineGroup> LineGroups => Set<LineGroup>();
        public DbSet<Drawing> Drawings => Set<Drawing>();
        public DbSet<PipeLineSpec> PipeLineSpecs => Set<PipeLineSpec>();
        public DbSet<LineGroupDrawing> LineGroupDrawings => Set<LineGroupDrawing>();
        public DbSet<GroupOverride> GroupOverrides => Set<GroupOverride>();

        protected override void OnModelCreating(ModelBuilder modelBuilder)
        {
            modelBuilder.Entity<LineGroup>(e =>
            {
                e.ToTable("LineGroups");
                e.HasKey(x => x.Id);
                e.Property(x => x.GroupName).IsRequired().HasMaxLength(200);
                e.Property(x => x.CreatedAt).ValueGeneratedOnAdd().HasDefaultValueSql("CURRENT_TIMESTAMP");
                e.HasIndex(x => x.GroupName).IsUnique();
            });

            modelBuilder.Entity<Drawing>(e =>
            {
                e.ToTable("Drawings");
                e.HasKey(x => x.Id);
                e.Property(x => x.DwgNumber).IsRequired().HasMaxLength(50);
                e.Property(x => x.Title).HasMaxLength(300);
                e.Property(x => x.DxfPath).HasMaxLength(500);
                e.Property(x => x.CreatedAt).ValueGeneratedOnAdd().HasDefaultValueSql("CURRENT_TIMESTAMP");
                e.HasIndex(x => x.DwgNumber).IsUnique();
            });

            modelBuilder.Entity<PipeLineSpec>(e =>
            {
                e.ToTable("PipeLineSpecs");
                e.HasKey(x => x.Id);
                e.Property(x => x.Media).HasMaxLength(200);
                e.Property(x => x.Unit).HasMaxLength(50);
                e.Property(x => x.Flange).HasMaxLength(50);
                e.Property(x => x.EndFlange).HasMaxLength(50);
                e.Property(x => x.EndLine).HasMaxLength(100);
                e.Property(x => x.Nd).HasMaxLength(20);
                e.Property(x => x.DwgNumber).IsRequired().HasMaxLength(50);
                e.Property(x => x.CreatedAt).ValueGeneratedOnAdd().HasDefaultValueSql("CURRENT_TIMESTAMP");
                e.HasIndex(x => x.DwgNumber);
            });

            modelBuilder.Entity<LineGroupDrawing>(e =>
            {
                e.ToTable("LineGroupDrawings");
                e.HasKey(x => x.Id);
                e.Property(x => x.DwgNumber).IsRequired().HasMaxLength(50);
                e.Property(x => x.MatchType).IsRequired().HasMaxLength(20);
                e.Property(x => x.CreatedAt).ValueGeneratedOnAdd().HasDefaultValueSql("CURRENT_TIMESTAMP");
                e.HasIndex(x => new { x.LineGroupId, x.DwgNumber }).IsUnique();

                e.HasOne(x => x.LineGroup)
                    .WithMany(g => g.LineGroupDrawings)
                    .HasForeignKey(x => x.LineGroupId)
                    .OnDelete(DeleteBehavior.Cascade);

                e.HasOne(x => x.PipeLineSpec)
                    .WithMany()
                    .HasForeignKey(x => x.PipeLineSpecId)
                    .OnDelete(DeleteBehavior.SetNull);
            });

            modelBuilder.Entity<GroupOverride>(e =>
            {
                e.ToTable("GroupOverrides");
                e.HasKey(x => x.Id);
                e.Property(x => x.GroupName).IsRequired().HasMaxLength(200);
                e.Property(x => x.DwgNumber).IsRequired().HasMaxLength(50);
                e.Property(x => x.CreatedAt).ValueGeneratedOnAdd().HasDefaultValueSql("CURRENT_TIMESTAMP");
                e.HasIndex(x => new { x.GroupName, x.DwgNumber }).IsUnique();
            });
        }
    }
}