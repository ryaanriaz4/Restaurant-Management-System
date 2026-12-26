using Microsoft.EntityFrameworkCore;
using RestaurantManagement.Data;
using RestaurantManagement.DTOs;
using RestaurantManagement.Models;

namespace RestaurantManagement.Services;

public interface IContactService
{
    Task<(bool Ok, string Message)> SendAsync(User user, ContactRequest request);
    Task<List<object>> ListAsync();
}

public class ContactService : IContactService
{
    private readonly AppDbContext _db;

    public ContactService(AppDbContext db)
    {
        _db = db;
    }

    public async Task<(bool Ok, string Message)> SendAsync(User user, ContactRequest request)
    {
        if (user.Customer == null)
            return (false, "Only a customer profile can send a message.");

        var subject = request.Subject.Trim();
        var text = request.MessageText.Trim();
        if (subject.Length < 3 || text.Length < 5)
            return (false, "Enter a subject and a message.");

        _db.ContactMessages.Add(new ContactMessage
        {
            CustomerId = user.Customer.CustomerId,
            Subject = subject.Length > 150 ? subject[..150] : subject,
            MessageText = text.Length > 1000 ? text[..1000] : text,
            SentAt = DateTime.Now
        });
        await _db.SaveChangesAsync();
        return (true, "Message sent to the restaurant.");
    }

    public async Task<List<object>> ListAsync()
    {
        var rows = await _db.ContactMessages
            .Include(m => m.Customer).ThenInclude(c => c.User)
            .OrderByDescending(m => m.SentAt)
            .Take(200)
            .ToListAsync();

        return rows.Select(m => (object)new
        {
            m.MessageId,
            m.Subject,
            m.MessageText,
            m.SentAt,
            customerName = m.Customer.User.FullName,
            email = m.Customer.User.Email,
            m.Customer.Phone
        }).ToList();
    }
}
