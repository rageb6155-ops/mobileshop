using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using MobileShopSystem.Data;
using MobileShopSystem.Services;

namespace MobileShopSystem.Controllers
{
    public class AdminController : Controller
    {
        private readonly AppDbContext _context;
        private readonly NotificationService _notificationService;

        public AdminController(AppDbContext context, NotificationService notificationService)
        {
            _context = context;
            _notificationService = notificationService;
        }

        public async Task<IActionResult> Settings()
        {
            if (HttpContext.Session.GetString("IsAdmin") != "True")
                return RedirectToAction("Login", "Account");

            return View(await _context.Users.ToListAsync());
        }

        public async Task<IActionResult> ToggleBlock(int id)
        {
            var user = await _context.Users.FindAsync(id);
            var currentUsername = HttpContext.Session.GetString("Username") ?? "System";

            if (user != null)
            {
                var wasBlocked = user.IsBlocked;
                user.IsBlocked = !user.IsBlocked;
                await _context.SaveChangesAsync();

                if (!wasBlocked && user.IsBlocked)
                {
                    await _notificationService.SendUserBlockedNotification(user.Id, user.Username, currentUsername);
                }
                else if (wasBlocked && !user.IsBlocked)
                {
                    await _notificationService.SendUserUnblockedNotification(user.Id, user.Username, currentUsername);
                }
            }
            return RedirectToAction("Settings");
        }

        public async Task<IActionResult> ToggleAdmin(int id)
        {
            var user = await _context.Users.FindAsync(id);
            var currentUsername = HttpContext.Session.GetString("Username") ?? "System";

            if (user != null)
            {
                var wasAdmin = user.IsAdmin;
                user.IsAdmin = !user.IsAdmin;
                await _context.SaveChangesAsync();

                if (!wasAdmin && user.IsAdmin)
                {
                    await _notificationService.SendUserPromotedNotification(user.Id, user.Username, currentUsername);
                }
                else if (wasAdmin && !user.IsAdmin)
                {
                    await _notificationService.SendUserDemotedNotification(user.Id, user.Username, currentUsername);
                }
            }
            return RedirectToAction("Settings");
        }

        public async Task<IActionResult> Approve(int id)
        {
            var user = await _context.Users.FindAsync(id);
            if (user != null)
            {
                user.IsApproved = true;
                await _context.SaveChangesAsync();

                await _notificationService.SendUserApprovedNotification(user.Id, user.Username);
            }
            return RedirectToAction("Settings");
        }

        // ==================== إضافة زر الباركود ====================
        public async Task<IActionResult> GenerateQRForUser(int id)
        {
            var user = await _context.Users.FindAsync(id);
            if (user == null)
                return NotFound();

            ViewBag.User = user;
            return View("QRCodeDisplay", user);
        }
    }
}