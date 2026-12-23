using Microsoft.EntityFrameworkCore;
using Shared.Entities;

namespace Server.Data;

public class EduSubmitDbContext : DbContext
{
    public EduSubmitDbContext(DbContextOptions<EduSubmitDbContext> options) : base(options) { }

    public DbSet<Student> Students => Set<Student>();
    public DbSet<Assignment> Assignments => Set<Assignment>();
    public DbSet<Submission> Submissions => Set<Submission>();
}
