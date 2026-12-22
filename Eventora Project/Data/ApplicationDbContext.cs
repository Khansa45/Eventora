using Eventora_Project.Models;
using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;

namespace Eventora_Project.Data
{
    public class ApplicationDbContext : IdentityDbContext<ApplicationUser>
    {
        public ApplicationDbContext(DbContextOptions<ApplicationDbContext> options)
            : base(options) { }

        public DbSet<Event> Events { get; set; }
        public DbSet<Category> Categories { get; set; }
        public DbSet<Registration> Registrations { get; set; }

        protected override void OnModelCreating(ModelBuilder builder)
        {
            base.OnModelCreating(builder);

            builder.Entity<Event>()
                .HasOne(e => e.Category)
                .WithMany(c => c.Events)
                .HasForeignKey(e => e.CategoryId)
                .OnDelete(DeleteBehavior.Restrict);

            builder.Entity<Registration>()
                .HasOne(r => r.Event)
                .WithMany(e => e.Registrations)
                .HasForeignKey(r => r.EventId)
                .OnDelete(DeleteBehavior.Restrict);

            builder.Entity<Registration>()
                .HasIndex(r => new { r.EventId, r.StudentId })
                .IsUnique();

            builder.Entity<Event>()
                .ToTable(table => table.HasCheckConstraint(
                    "CK_Events_Capacity",
                    "[AvailableSeats] >= 0 AND [AvailableSeats] <= [TotalCapacity] AND [TotalCapacity] >= 1 AND [TotalCapacity] <= 5000"));

            builder.Entity<Category>().HasData(
                new Category { Id = 1, Name = "Technology" },
                new Category { Id = 2, Name = "Sports" },
                new Category { Id = 3, Name = "Cultural" },
                new Category { Id = 4, Name = "Academic" }
            );
        }
    }
}