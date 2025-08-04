using Microsoft.EntityFrameworkCore;
using System;
using System.ComponentModel.DataAnnotations;



public class Position
{
    [Key]
    public long GroupId { get; set; }
    public long LastProcessedMessageId { get; set; }
    public int ProcessedCount { get; set; }
}
public class Bio
{
    [Key]
    public long UserId { get; set; }
    public string Username { get; set; }
    public string FirstName { get; set; }
    public string LastName { get; set; }
}

public class Comment
{
    public int CommentId { get; set; }
    public long TelegramCommentId { get; set; }
    public string Text { get; set; }
    public DateTime Timestamp { get; set; }
    public long UserId { get; set; }
    public long PostId { get; set; }
}



public class Group
{
    public long GroupId { get; set; }
    public string GroupName { get; set; }
    public List<TelegramMessage> Messages { get; set; } // Navigation property
}

public class TelegramMessage
{
    public int MessageId { get; set; }
    public long TelegramMessageId { get; set; }
    public string Text { get; set; }
    public DateTime Timestamp { get; set; }
    public long UserId { get; set; }
    public long GroupId { get; set; }

    public Group Group { get; set; } // Навигационное свойство
}

public class TelegramDbContext : DbContext
{
    public TelegramDbContext(DbContextOptions<TelegramDbContext> options) : base(options) { }
    public DbSet<Bio> Bios { get; set; }
    public DbSet<Group> Groups { get; set; }
    public DbSet<TelegramMessage> Messages { get; set; }
    public DbSet<Comment> Comments { get; set; }
    public DbSet<Position> Positions { get; set; }

    protected override void OnConfiguring(DbContextOptionsBuilder optionsBuilder)
    {
        optionsBuilder.UseNpgsql("Host=localhost;Port=5432;Database=TelegramDB;Username=postgres;Password=postgres");
    }

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<Bio>().HasKey(b => b.UserId);
        modelBuilder.Entity<Group>().HasKey(g => g.GroupId);
        modelBuilder.Entity<TelegramMessage>().HasKey(m => m.MessageId);
        modelBuilder.Entity<Comment>().HasKey(c => c.CommentId);
        modelBuilder.Entity<Position>().HasKey(p => p.GroupId);

        // Configure relationship
        modelBuilder.Entity<TelegramMessage>()
            .HasOne(m => m.Group)
            .WithMany(g => g.Messages)
            .HasForeignKey(m => m.GroupId);
    }
}

public class GroupSummaryDto
{
    public long GroupId { get; set; }
    public string GroupName { get; set; }
    public DateTime? LastMessageDate { get; set; }
    public int MessageCount { get; set; }
    public int UniqueUsers { get; set; }
}

public class UserGroupActivityDto
{
    public long GroupId { get; set; }
    public string GroupName { get; set; }
    public int MessageCount { get; set; }
    public DateTime? LastActivity { get; set; }
}

public class UserListDto
{
    public long UserId { get; set; }
    public string Username { get; set; }
    public string FirstName { get; set; }
    public string LastName { get; set; }
    public int MessageCount { get; set; }
}