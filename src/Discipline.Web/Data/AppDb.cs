using Microsoft.EntityFrameworkCore;

namespace Discipline.Web.Data;

public class AppDb(DbContextOptions<AppDb> options) : DbContext(options)
{
    public DbSet<Exercise> Exercises => Set<Exercise>();
    public DbSet<WorkoutProgram> Programs => Set<WorkoutProgram>();
    public DbSet<WorkoutDay> Days => Set<WorkoutDay>();
    public DbSet<DayExercise> DayExercises => Set<DayExercise>();
    public DbSet<LiftTrack> LiftTracks => Set<LiftTrack>();
    public DbSet<Session> Sessions => Set<Session>();
    public DbSet<SessionExercise> SessionExercises => Set<SessionExercise>();
    public DbSet<SessionSet> SessionSets => Set<SessionSet>();
    public DbSet<AppSetting> Settings => Set<AppSetting>();
    public DbSet<Goal> Goals => Set<Goal>();
    public DbSet<BodyWeight> BodyWeights => Set<BodyWeight>();
    public DbSet<FoodEntry> Foods => Set<FoodEntry>();
    public DbSet<SavedFood> SavedFoods => Set<SavedFood>();
    public DbSet<Recipe> Recipes => Set<Recipe>();
    public DbSet<RecipeItem> RecipeItems => Set<RecipeItem>();

    protected override void OnModelCreating(ModelBuilder b)
    {
        b.Entity<Exercise>(e =>
        {
            e.HasIndex(x => x.Key).IsUnique();
            e.Property(x => x.PrimaryMuscle).HasConversion<string>().HasMaxLength(20);
            e.Property(x => x.Equipment).HasConversion<string>().HasMaxLength(20);
            e.Property(x => x.Tracking).HasConversion<string>().HasMaxLength(20);
        });
        b.Entity<WorkoutProgram>(e =>
        {
            e.ToTable("Programs");
            e.HasIndex(x => x.Key).IsUnique();
            e.HasMany(x => x.Days).WithOne(x => x.Program).HasForeignKey(x => x.ProgramId).OnDelete(DeleteBehavior.Cascade);
        });
        b.Entity<WorkoutDay>(e =>
            e.HasMany(x => x.Exercises).WithOne(x => x.WorkoutDay).HasForeignKey(x => x.WorkoutDayId).OnDelete(DeleteBehavior.Cascade));
        b.Entity<DayExercise>(e =>
        {
            e.Property(x => x.Rule).HasConversion<string>().HasMaxLength(20);
            e.HasOne(x => x.Exercise).WithMany().HasForeignKey(x => x.ExerciseId).OnDelete(DeleteBehavior.Restrict);
        });
        b.Entity<LiftTrack>(e => e.HasIndex(x => new { x.ProgramId, x.ExerciseId, x.Track }).IsUnique());
        b.Entity<Goal>(e =>
        {
            e.Property(x => x.Kind).HasConversion<string>().HasMaxLength(20);
            e.HasOne(x => x.Exercise).WithMany().HasForeignKey(x => x.ExerciseId).OnDelete(DeleteBehavior.Cascade);
        });
        b.Entity<Session>(e =>
        {
            e.Property(x => x.Status).HasConversion<string>().HasMaxLength(20);
            e.HasIndex(x => x.StartedAt);
            e.HasMany(x => x.Exercises).WithOne(x => x.Session).HasForeignKey(x => x.SessionId).OnDelete(DeleteBehavior.Cascade);
        });
        b.Entity<SessionExercise>(e =>
        {
            e.Property(x => x.Rule).HasConversion<string>().HasMaxLength(20);
            e.Property(x => x.Outcome).HasConversion<string>().HasMaxLength(20);
            e.Property(x => x.Feel).HasConversion<string>().HasMaxLength(10);
            e.HasOne(x => x.Exercise).WithMany().HasForeignKey(x => x.ExerciseId).OnDelete(DeleteBehavior.Restrict);
            e.HasMany(x => x.Sets).WithOne(x => x.SessionExercise).HasForeignKey(x => x.SessionExerciseId).OnDelete(DeleteBehavior.Cascade);
        });
        b.Entity<SessionSet>(e => e.Property(x => x.Kind).HasConversion<string>().HasMaxLength(10));
        b.Entity<AppSetting>(e => e.HasKey(x => x.Key));
        b.Entity<FoodEntry>(e =>
        {
            e.Property(x => x.Name).HasMaxLength(80);
            e.HasIndex(x => x.AtUtc);
            // A log entry keeps its own values; deleting the saved food or recipe only unlinks it [NUT-11, NUT-12].
            e.HasOne<SavedFood>().WithMany().HasForeignKey(x => x.SavedFoodId).OnDelete(DeleteBehavior.SetNull);
            e.HasOne<Recipe>().WithMany().HasForeignKey(x => x.RecipeId).OnDelete(DeleteBehavior.SetNull);
        });
        b.Entity<SavedFood>(e =>
        {
            e.Property(x => x.Name).HasMaxLength(80);
            e.Property(x => x.Serving).HasMaxLength(40);
            e.Property(x => x.Labels).HasMaxLength(300);
        });
        b.Entity<Recipe>(e =>
        {
            e.Property(x => x.Name).HasMaxLength(80);
            e.Property(x => x.Labels).HasMaxLength(300);
            e.HasMany(x => x.Items).WithOne(x => x.Recipe).HasForeignKey(x => x.RecipeId).OnDelete(DeleteBehavior.Cascade);
        });
        // A food a recipe uses can't be deleted [NUT-11].
        b.Entity<RecipeItem>(e => e.HasOne(x => x.Food).WithMany().HasForeignKey(x => x.SavedFoodId).OnDelete(DeleteBehavior.Restrict));
        b.Entity<BodyWeight>(e =>
        {
            e.Property(x => x.Source).HasMaxLength(10);
            e.HasIndex(x => x.AtUtc);
        });
    }
}
