namespace LP.Entity
{
    using Microsoft.EntityFrameworkCore;
    using System.Reflection.Emit;

    public class ApplicationContext : DbContext
    {
        public DbSet<Interest> Interests { get; set; } = null!;
        public DbSet<User> Users { get; set; } = null!;
        public DbSet<EmailConfirmation> EmailConfirmations { get; set; }
        public DbSet<PasswordResetToken> PasswordResetTokens { get; set; } = null!;
        public DbSet<UserInterest> UserInterests { get; set; } = null!;
        public DbSet<UserQuestion> UserQuestions { get; set; } = null!;
        public DbSet<Profile> Profiles { get; set; } = null!;
        public DbSet<Photo> Photos { get; set; } = null!;
        public DbSet<PhotoMain> PhotoMain { get; set; } = null!;
        public DbSet<City> Cities { get; set; } = null!;
        public DbSet<Message> Messages { get; set; } = null!;
        public DbSet<Chat> Chats { get; set; } = null!;
        public DbSet<ChatReview> ChatReviews { get; set; } = null!;
        public DbSet<ChatReviewCriterion> ChatReviewCriteria { get; set; } = null!;
        public DbSet<ReviewCriterion> ReviewCriteria { get; set; } = null!;
        public DbSet<Vote> Votes { get; set; } = null!;
        public DbSet<Event> Events { get; set; } = null!;
        public DbSet<EventSource> EventSources { get; set; } = null!;
        public DbSet<NewsItem> NewsItems { get; set; } = null!;
        public DbSet<JournalSource> JournalSources { get; set; } = null!;
        public DbSet<Reject> Rejects { get; set; } = null!;
        public DbSet<MeetingRouteOption> MeetingRouteOptions { get; set; } = null!;
        public DbSet<MeetingRouteText> MeetingRouteTexts { get; set; } = null!;
        public DbSet<MeetingRouteChoice> MeetingRouteChoices { get; set; } = null!;
        public ApplicationContext(DbContextOptions<ApplicationContext> options)
            : base(options)
        {
            //Database.EnsureCreated();   // создаем базу данных при первом обращении
        }

        protected override void OnModelCreating(ModelBuilder md)
        {
            //base.OnModelCreating(md);
            md.Entity<User>(ent =>
            {
                ent.Property(o => o.Id).HasColumnOrder(0);
                ent.Property(o => o.Caption).HasColumnOrder(1);
                ent.HasOne<Profile>();
                ent.HasMany<Connectity>();
                ent.HasIndex(u => u.Email).IsUnique();
            });

            md.Entity<EmailConfirmation>()
                .HasOne(ec => ec.User)
                .WithOne(u => u.EmailConfirmation)
                .HasForeignKey<EmailConfirmation>(ec => ec.UserId)
                .OnDelete(DeleteBehavior.Cascade);

            md.Entity<PasswordResetToken>()
                .HasOne(pr => pr.User)
                .WithOne(u => u.PasswordResetToken)
                .HasForeignKey<PasswordResetToken>(pr => pr.UserId)
                .OnDelete(DeleteBehavior.Cascade);

            md.Entity<City>()
                .HasIndex(c => c.Name)           // ✅ Basic index
                .IsUnique()                      // ✅ Unique constraint (optional)
                .HasDatabaseName("IX_City_Name"); // ✅ Custom name (optional)

            md.Entity<Vote>(builder =>
            {
                builder.HasIndex(v => new {v.Owner, v.Like});
                builder.HasIndex(v => new { v.Like, v.Owner });
                builder.HasIndex(v => new { v.Like, v.IsLike });
                builder.HasIndex(v => new { v.Like, v.IsViewed });
                builder.HasIndex(v => new { v.Like, v.IsLike, v.IsViewed });
            });

            md.Entity<Message>(builder =>
            {
                builder.HasIndex(v => new {v.ChatId, v.Time }).IsDescending(false, false);
            });

            md.Entity<ChatReviewCriterion>(builder =>
            {
                builder.HasKey(x => new { x.ChatReviewId, x.ReviewCriterionId });
                builder.HasOne<ChatReview>()
                    .WithMany()
                    .HasForeignKey(x => x.ChatReviewId)
                    .OnDelete(DeleteBehavior.Cascade);
                builder.HasOne<ReviewCriterion>()
                    .WithMany()
                    .HasForeignKey(x => x.ReviewCriterionId)
                    .OnDelete(DeleteBehavior.Restrict);
            });

            md.Entity<EventSource>(builder =>
            {
                builder.Property(x => x.Type).HasConversion<string>().HasMaxLength(20);
                builder.HasIndex(x => x.IsEnabled);
            });

            md.Entity<Event>(builder =>
            {
                builder.Property(x => x.Status).HasConversion<string>().HasMaxLength(20);
                builder.HasIndex(x => x.Slug).IsUnique();
                builder.HasIndex(x => new { x.Status, x.StartsAt });
                builder.HasIndex(x => new { x.SourceId, x.ExternalId })
                    .IsUnique()
                    .HasFilter("[ExternalId] IS NOT NULL");
                builder.HasOne(x => x.Source)
                    .WithMany(x => x.Events)
                    .HasForeignKey(x => x.SourceId)
                    .OnDelete(DeleteBehavior.SetNull);
            });

            md.Entity<JournalSource>(builder =>
            {
                builder.Property(x => x.Type).HasConversion<string>().HasMaxLength(20);
                builder.HasIndex(x => x.IsEnabled);
            });

            md.Entity<NewsItem>(builder =>
            {
                builder.Property(x => x.Status).HasConversion<string>().HasMaxLength(20);
                builder.HasIndex(x => x.Slug).IsUnique();
                builder.HasIndex(x => new { x.Status, x.PublishedAt });
                builder.HasIndex(x => new { x.Status, x.Topic });
                builder.HasIndex(x => new { x.SourceId, x.ExternalId })
                    .IsUnique()
                    .HasFilter("[SourceId] IS NOT NULL AND [ExternalId] IS NOT NULL");
                builder.HasOne(x => x.Source)
                    .WithMany(x => x.Items)
                    .HasForeignKey(x => x.SourceId)
                    .OnDelete(DeleteBehavior.SetNull);
            });

            md.Entity<Reject>(entity =>
            {
                entity.HasOne<User>()  // без указания навигационного свойства
                    .WithMany()
                    .HasForeignKey(r => r.Owner)
                    .OnDelete(DeleteBehavior.Cascade);
                // Индексы для производительности
                entity.HasIndex(r => r.Owner)
                    .HasDatabaseName("IX_Rejects_Owner");

                entity.HasIndex(r => r.UserId)
                    .HasDatabaseName("IX_Rejects_UserId");

                // Составной индекс, если часто ищете по обоим полям
                entity.HasIndex(r => new { r.Owner, r.UserId })
                    .HasDatabaseName("IX_Rejects_Owner_UserId");
            });

            md.Entity<MeetingRouteChoice>(entity =>
            {
                entity.HasIndex(x => new { x.PairLeft, x.PairRight })
                    .HasDatabaseName("IX_MeetingRouteChoices_Pair");
            });

            //md.Entity<PhotoMain>().ToTable("PhotoMains").HasKey(x=>x.PhotoId);
            //md.Entity<Photo>().ToTable("Photos").HasOne<PhotoMain>();

            //_ = Users.FirstOrDefault();
        }
    }
}
