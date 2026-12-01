using Microsoft.EntityFrameworkCore;

namespace Memories.Api.Data;

/// <summary>A person using Memories. Each user owns exactly one private Blob Storage container.</summary>
public class User
{
    public Guid Id { get; set; }
    public string DisplayName { get; set; } = "";
    /// <summary>The user's own container, <c>u-&lt;id&gt;</c> (see <see cref="Storage.ContainerNames"/>).</summary>
    public string Container { get; set; } = "";
    /// <summary>Lower-case Gmail address, for users who sign in with Google. Null for users paired by setup code.</summary>
    public string? Email { get; set; }
    /// <summary>Google's permanent id for the account ("sub"), set on first Google sign-in.</summary>
    public string? GoogleSubject { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
}

/// <summary>A Gmail address the admin has approved. Only these can sign in with Google.</summary>
public class AllowedEmail
{
    /// <summary>Lower-case address; the key.</summary>
    public string Email { get; set; } = "";
    public string DisplayName { get; set; } = "";
    public DateTimeOffset AddedAt { get; set; }
}

/// <summary>A phone paired to a user. Requests are signed with the key kept in that phone's Android Keystore.</summary>
public class Device
{
    public Guid Id { get; set; }
    public Guid UserId { get; set; }
    public string Name { get; set; } = "";
    /// <summary>The phone's public key: P-256, SubjectPublicKeyInfo (DER), base64.</summary>
    public string PublicKey { get; set; } = "";
    public DateTimeOffset PairedAt { get; set; }
    public DateTimeOffset? RevokedAt { get; set; }
}

/// <summary>A one-time code that pairs a phone to a user. Only its SHA-256 hash is stored.</summary>
public class SetupCode
{
    public Guid Id { get; set; }
    public Guid UserId { get; set; }
    public string CodeHash { get; set; } = "";
    public DateTimeOffset ExpiresAt { get; set; }
    public DateTimeOffset? UsedAt { get; set; }
}

/// <summary>A photo or video. The file itself is in the user's container under <c>originals/&lt;id&gt;</c>.</summary>
public class Photo
{
    public Guid Id { get; set; }
    public Guid UserId { get; set; }
    public string FileName { get; set; } = "";
    public string ContentType { get; set; } = "";
    public long SizeBytes { get; set; }
    /// <summary>Lower-case hex SHA-256 of the file, for spotting exact duplicates.</summary>
    public string Sha256 { get; set; } = "";
    public DateTimeOffset? TakenAt { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
    public bool Uploaded { get; set; }
}

public class MemoriesDb(DbContextOptions<MemoriesDb> options) : DbContext(options)
{
    public DbSet<User> Users => Set<User>();
    public DbSet<Device> Devices => Set<Device>();
    public DbSet<SetupCode> SetupCodes => Set<SetupCode>();
    public DbSet<Photo> Photos => Set<Photo>();
    public DbSet<AllowedEmail> AllowedEmails => Set<AllowedEmail>();

    protected override void OnModelCreating(ModelBuilder b)
    {
        b.Entity<User>(e =>
        {
            e.Property(x => x.DisplayName).HasMaxLength(100);
            e.Property(x => x.Container).HasMaxLength(63);
            e.HasIndex(x => x.Container).IsUnique();
            e.Property(x => x.Email).HasMaxLength(254);
            e.Property(x => x.GoogleSubject).HasMaxLength(255);
            // Filtered, so many users without an email (setup-code users) are fine on SQL Server too.
            e.HasIndex(x => x.Email).IsUnique().HasFilter("[Email] IS NOT NULL");
            e.HasIndex(x => x.GoogleSubject).IsUnique().HasFilter("[GoogleSubject] IS NOT NULL");
        });
        b.Entity<AllowedEmail>(e =>
        {
            e.HasKey(x => x.Email);
            e.Property(x => x.Email).HasMaxLength(254);
            e.Property(x => x.DisplayName).HasMaxLength(100);
        });
        b.Entity<Device>(e =>
        {
            e.Property(x => x.Name).HasMaxLength(100);
            e.Property(x => x.PublicKey).HasMaxLength(500);
            e.HasIndex(x => x.UserId);
            e.HasOne<User>().WithMany().HasForeignKey(x => x.UserId).OnDelete(DeleteBehavior.Cascade);
        });
        b.Entity<SetupCode>(e =>
        {
            e.Property(x => x.CodeHash).HasMaxLength(64);
            e.HasIndex(x => x.CodeHash).IsUnique();
            e.HasOne<User>().WithMany().HasForeignKey(x => x.UserId).OnDelete(DeleteBehavior.Cascade);
        });
        b.Entity<Photo>(e =>
        {
            e.Property(x => x.FileName).HasMaxLength(255);
            e.Property(x => x.ContentType).HasMaxLength(100);
            e.Property(x => x.Sha256).HasMaxLength(64);
            e.HasIndex(x => new { x.UserId, x.Sha256 }).IsUnique();
            e.HasOne<User>().WithMany().HasForeignKey(x => x.UserId).OnDelete(DeleteBehavior.Cascade);
        });
    }
}
