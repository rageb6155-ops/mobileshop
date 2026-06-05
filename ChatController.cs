using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.SignalR;
using Microsoft.EntityFrameworkCore;
using MobileShopSystem.Data;
using MobileShopSystem.Hubs;
using MobileShopSystem.Models;
using MobileShopSystem.Services;
using System.Text.RegularExpressions;

namespace MobileShopSystem.Controllers
{
    public class ChatController : Controller
    {
        private readonly AppDbContext _context;
        private readonly IHubContext<ChatHub> _hubContext;
        private readonly NotificationService _notificationService;
        private readonly IHttpContextAccessor _httpContextAccessor;
        private readonly IWebHostEnvironment _env;

        public ChatController(
            AppDbContext context,
            IHubContext<ChatHub> hubContext,
            NotificationService notificationService,
            IHttpContextAccessor httpContextAccessor,
            IWebHostEnvironment env)
        {
            _context = context;
            _hubContext = hubContext;
            _notificationService = notificationService;
            _httpContextAccessor = httpContextAccessor;
            _env = env;
        }

        private int? GetCurrentUserId()
        {
            return _httpContextAccessor.HttpContext?.Session.GetInt32("UserId");
        }

        private string GetCurrentUsername()
        {
            return _httpContextAccessor.HttpContext?.Session.GetString("Username") ?? "Unknown";
        }

        private async Task<bool> IsCurrentUserAdminFromDb()
        {
            var userId = GetCurrentUserId();
            if (userId == null) return false;
            var user = await _context.Users.FindAsync(userId.Value);
            return user != null && user.IsAdmin;
        }

        // ========== الصفحة الرئيسية ==========
        public async Task<IActionResult> Index()
        {
            var userId = GetCurrentUserId();
            if (userId == null) return RedirectToAction("Login", "Account");

            var isAdmin = await IsCurrentUserAdminFromDb();

            IQueryable<Chat> chatsQuery;
            if (isAdmin)
            {
                chatsQuery = _context.Chats
                    .Include(c => c.Members).ThenInclude(m => m.User)
                    .Include(c => c.Messages.OrderByDescending(m => m.SentAt).Take(1))
                    .Where(c => !c.Members.Any(m => m.DeletedAt != null && m.UserId == userId) || c.Members.Any());
            }
            else
            {
                chatsQuery = _context.Chats
                    .Include(c => c.Members).ThenInclude(m => m.User)
                    .Include(c => c.Messages.OrderByDescending(m => m.SentAt).Take(1))
                    .Where(c => c.Members.Any(m => m.UserId == userId && m.DeletedAt == null));
            }

            var chats = await chatsQuery
                .Select(c => new
                {
                    c.Id,
                    c.Name,
                    Type = (int)c.Type,
                    LastMessage = c.Messages.OrderByDescending(m => m.SentAt).FirstOrDefault() != null ?
                        c.Messages.OrderByDescending(m => m.SentAt).First().Message : "",
                    LastMessageTime = c.Messages.OrderByDescending(m => m.SentAt).FirstOrDefault() != null ?
                        c.Messages.OrderByDescending(m => m.SentAt).First().SentAt : (DateTime?)null,
                    UnreadCount = c.Messages.Count(m => !m.IsRead && m.SenderId != userId && m.DeletedByUserId != userId),
                    Members = c.Members.Select(m => new { m.UserId, Username = m.User != null ? m.User.Username : "", IsOnline = m.User != null ? m.User.IsOnline : false, m.DeletedAt }),
                    IsPinned = c.Members.Where(m => m.UserId == userId).Select(m => m.IsPinned).FirstOrDefault()
                })
                .OrderByDescending(c => c.LastMessageTime)
                .ToListAsync();

            var availableUsers = await _context.Users
                .Where(u => u.Id != userId && u.IsApproved && !u.IsDeleted && u.IsActive)
                .Select(u => new ChatUserViewModel
                {
                    Id = u.Id,
                    Username = u.Username,
                    IsOnline = u.IsOnline,
                    LastActivity = u.LastActivity,
                    IsAdmin = u.IsAdmin,
                    Phone = u.Phone ?? ""
                })
                .ToListAsync();

            var quickReplies = new List<string> {
                "مرحباً! كيف يمكنني مساعدتك؟",
                "شكراً لتواصلك معنا",
                "سأتأكد من ذلك وأعود إليك",
                "هل هناك شيء آخر يمكنني مساعدتك به؟"
            };

            ViewBag.QuickReplies = quickReplies;
            ViewBag.CurrentUserId = userId;
            ViewBag.CurrentUsername = GetCurrentUsername();
            ViewBag.IsAdmin = isAdmin;
            ViewBag.AvailableUsers = availableUsers;
            ViewBag.UnreadCount = await GetTotalUnreadCount(userId.Value);

            return View(chats);
        }

        // ========== الحصول على جميع الدردشات ==========
        [HttpGet]
        public async Task<IActionResult> GetChats()
        {
            var userId = GetCurrentUserId();
            if (userId == null) return Json(new { success = false });

            var isAdmin = await IsCurrentUserAdminFromDb();

            IQueryable<Chat> chatsQuery;
            if (isAdmin)
            {
                chatsQuery = _context.Chats
                    .Include(c => c.Members).ThenInclude(m => m.User)
                    .Include(c => c.Messages.OrderByDescending(m => m.SentAt).Take(1))
                    .Where(c => !c.Members.Any(m => m.DeletedAt != null && m.UserId == userId) || c.Members.Any());
            }
            else
            {
                chatsQuery = _context.Chats
                    .Include(c => c.Members).ThenInclude(m => m.User)
                    .Include(c => c.Messages.OrderByDescending(m => m.SentAt).Take(1))
                    .Where(c => c.Members.Any(m => m.UserId == userId && m.DeletedAt == null));
            }

            var chats = await chatsQuery
                .Select(c => new
                {
                    c.Id,
                    c.Name,
                    Type = (int)c.Type,
                    LastMessage = c.Messages.OrderByDescending(m => m.SentAt).FirstOrDefault() != null ?
                        c.Messages.OrderByDescending(m => m.SentAt).First().Message : "",
                    LastMessageTime = c.Messages.OrderByDescending(m => m.SentAt).FirstOrDefault() != null ?
                        c.Messages.OrderByDescending(m => m.SentAt).First().SentAt : (DateTime?)null,
                    UnreadCount = c.Messages.Count(m => !m.IsRead && m.SenderId != userId && m.DeletedByUserId != userId),
                    Members = c.Members.Select(m => new { m.UserId, Username = m.User != null ? m.User.Username : "", IsOnline = m.User != null ? m.User.IsOnline : false }),
                    IsPinned = c.Members.Where(m => m.UserId == userId).Select(m => m.IsPinned).FirstOrDefault()
                })
                .OrderByDescending(c => c.LastMessageTime)
                .ToListAsync();

            return Json(new { success = true, chats = chats });
        }

        // ========== الحصول على معلومات المستخدم ==========
        [HttpGet]
        public async Task<IActionResult> GetUserInfo(int userId)
        {
            var currentUserId = GetCurrentUserId();
            if (currentUserId == null) return Unauthorized();

            var user = await _context.Users
                .Where(u => u.Id == userId)
                .Select(u => new
                {
                    u.Id,
                    u.Username,
                    u.Phone,
                    u.IsOnline,
                    u.LastActivity,
                    u.IsAdmin
                })
                .FirstOrDefaultAsync();

            if (user == null) return Json(new { success = false });

            var lastSeen = user.LastActivity.HasValue ? GetRelativeTime(user.LastActivity.Value) : "غير معروف";

            return Json(new
            {
                success = true,
                user = new
                {
                    user.Id,
                    user.Username,
                    Phone = user.Phone ?? "غير متوفر",
                    user.IsOnline,
                    user.LastActivity,
                    user.IsAdmin,
                    LastSeenText = user.IsOnline ? "متصل الآن" : $"آخر ظهور: {lastSeen}"
                }
            });
        }

        // ========== الحصول على المستخدمين المتاحين ==========
        [HttpGet]
        public async Task<IActionResult> GetAvailableUsers()
        {
            var userId = GetCurrentUserId();
            if (userId == null) return Unauthorized();

            var users = await _context.Users
                .Where(u => u.Id != userId && u.IsApproved && !u.IsDeleted && u.IsActive)
                .Select(u => new { u.Id, u.Username, u.IsOnline, u.IsAdmin, u.Phone })
                .ToListAsync();

            return Json(new { success = true, users = users });
        }

        // ========== الحصول على منشئ المجموعة ==========
        [HttpGet]
        public async Task<IActionResult> GetGroupCreator(int chatId)
        {
            var userId = GetCurrentUserId();
            if (userId == null) return Unauthorized();

            var chat = await _context.Chats.FindAsync(chatId);
            if (chat == null) return Json(new { success = false });

            return Json(new { success = true, creatorId = chat.CreatedBy });
        }

        // ========== الحصول على أعضاء المجموعة ==========
        [HttpGet]
        public async Task<IActionResult> GetGroupMembers(int chatId)
        {
            var userId = GetCurrentUserId();
            if (userId == null) return Unauthorized();

            var isAdmin = await IsCurrentUserAdminFromDb();
            var isMember = await _context.ChatMembers.AnyAsync(m => m.ChatId == chatId && m.UserId == userId && m.DeletedAt == null);

            if (!isMember && !isAdmin) return Forbid();

            var members = await _context.ChatMembers
                .Include(m => m.User)
                .Where(m => m.ChatId == chatId && m.DeletedAt == null)
                .Select(m => new
                {
                    m.UserId,
                    m.User.Username,
                    m.User.IsOnline,
                    m.User.LastActivity,
                    m.User.IsAdmin,
                    m.User.Phone,
                    JoinedAt = m.JoinedAt,
                    IsCreator = m.Chat.CreatedBy == m.UserId,
                    IsMuted = m.IsMuted,
                    MutedUntil = m.MutedUntil
                })
                .ToListAsync();

            return Json(new { success = true, members = members });
        }

        // ========== الحصول على الرسالة المثبتة ==========
        [HttpGet]
        public async Task<IActionResult> GetPinnedMessage(int chatId)
        {
            var userId = GetCurrentUserId();
            if (userId == null) return Unauthorized();

            var chat = await _context.Chats
                .Include(c => c.Messages)
                .FirstOrDefaultAsync(c => c.Id == chatId);

            if (chat == null) return Json(new { success = false });

            if (chat.PinnedMessageId.HasValue)
            {
                var message = await _context.ChatMessages
                    .Include(m => m.Sender)
                    .FirstOrDefaultAsync(m => m.Id == chat.PinnedMessageId.Value);

                if (message != null && !message.IsDeleted)
                {
                    return Json(new
                    {
                        success = true,
                        pinnedMessage = new
                        {
                            message.Id,
                            message.Message,
                            SenderName = message.Sender?.Username ?? ""
                        }
                    });
                }
            }

            return Json(new { success = true, pinnedMessage = (object)null });
        }

        // ========== إنشاء محادثة خاصة ==========
        [HttpPost]
        public async Task<IActionResult> CreatePrivateChat([FromBody] int targetUserId)
        {
            var userId = GetCurrentUserId();
            if (userId == null) return Unauthorized();

            var existingChat = await _context.Chats
                .FirstOrDefaultAsync(c => c.Type == ChatType.Private &&
                    c.Members.Any(m => m.UserId == userId && m.DeletedAt == null) &&
                    c.Members.Any(m => m.UserId == targetUserId && m.DeletedAt == null));

            if (existingChat != null)
            {
                return Json(new { success = true, chatId = existingChat.Id });
            }

            var chat = new Chat
            {
                Name = null,
                Type = ChatType.Private,
                CreatedBy = userId.Value,
                CreatedAt = DateTime.Now
            };
            _context.Chats.Add(chat);
            await _context.SaveChangesAsync();

            _context.ChatMembers.Add(new ChatMember { ChatId = chat.Id, UserId = userId.Value, JoinedAt = DateTime.Now });
            _context.ChatMembers.Add(new ChatMember { ChatId = chat.Id, UserId = targetUserId, JoinedAt = DateTime.Now });
            await _context.SaveChangesAsync();

            return Json(new { success = true, chatId = chat.Id });
        }

        // ========== إنشاء مجموعة جديدة ==========
        [HttpPost]
        public async Task<IActionResult> CreateGroupChat([FromBody] CreateGroupChatViewModel model)
        {
            var userId = GetCurrentUserId();
            if (userId == null) return Unauthorized();

            var isAdmin = await IsCurrentUserAdminFromDb();
            if (!isAdmin) return Forbid();

            if (string.IsNullOrEmpty(model.Name) || model.MemberIds == null || model.MemberIds.Count < 1)
            {
                return Json(new { success = false, message = "اسم المجموعة والأعضاء مطلوبين" });
            }

            var chat = new Chat
            {
                Name = model.Name,
                Type = ChatType.Group,
                CreatedBy = userId.Value,
                CreatedAt = DateTime.Now
            };
            _context.Chats.Add(chat);
            await _context.SaveChangesAsync();

            var allMembers = model.MemberIds.Distinct().ToList();
            if (!allMembers.Contains(userId.Value)) allMembers.Add(userId.Value);

            foreach (var memberId in allMembers)
            {
                _context.ChatMembers.Add(new ChatMember
                {
                    ChatId = chat.Id,
                    UserId = memberId,
                    JoinedAt = DateTime.Now
                });
            }
            await _context.SaveChangesAsync();

            foreach (var memberId in allMembers.Where(m => m != userId))
            {
                await _notificationService.SendNotification(
                    memberId,
                    "💬 مجموعة جديدة",
                    $"تمت إضافتك إلى مجموعة '{model.Name}'",
                    NotificationType.Info,
                    "/Chat/Index"
                );
            }

            return Json(new { success = true, chatId = chat.Id });
        }

        // ========== الحصول على الرسائل ==========
        [HttpGet]
        public async Task<IActionResult> GetMessages(int chatId, int lastMessageId = 0, int take = 50, bool loadOlder = false)
        {
            var userId = GetCurrentUserId();
            if (userId == null) return Unauthorized();

            var isAdmin = await IsCurrentUserAdminFromDb();
            var isMember = await _context.ChatMembers.AnyAsync(m => m.ChatId == chatId && m.UserId == userId && m.DeletedAt == null);

            if (!isMember && !isAdmin) return Forbid();

            var query = _context.ChatMessages
                .Include(m => m.Sender)
                .Where(m => m.ChatId == chatId && !m.IsDeleted && m.DeletedByUserId != userId);

            if (loadOlder && lastMessageId > 0)
            {
                query = query.Where(m => m.Id < lastMessageId);
            }
            else if (lastMessageId > 0)
            {
                query = query.Where(m => m.Id > lastMessageId);
            }

            var messages = await query
                .OrderBy(m => m.SentAt)
                .Take(take)
                .Select(m => new
                {
                    m.Id,
                    m.Message,
                    m.MessageType,
                    SentAt = m.SentAt,
                    m.SenderId,
                    SenderName = m.Sender != null ? m.Sender.Username : "",
                    m.IsRead,
                    m.AttachmentUrl,
                    m.IsDeleted,
                    m.DeletedForEveryone,
                    m.ReplyToMessageId,
                    m.ReplyToMessageText,
                    m.ReplyToSenderName,
                    m.VoiceNoteUrl,
                    m.VoiceNoteDuration,
                    Reactions = m.Reactions.Select(r => new { r.UserId, r.Reaction }).ToList(),
                    m.DeliveryStatus
                })
                .ToListAsync();

            return Json(new { success = true, messages = messages });
        }

        // ========== إرسال رسالة ==========
        [HttpPost]
        public async Task<IActionResult> SendMessage([FromForm] SendMessageViewModel model)
        {
            var userId = GetCurrentUserId();
            if (userId == null) return Unauthorized();

            if (string.IsNullOrWhiteSpace(model.Message) && model.Attachment == null)
            {
                return Json(new { success = false, message = "الرسالة أو المرفق مطلوب" });
            }

            var isAdmin = await IsCurrentUserAdminFromDb();
            var isMember = await _context.ChatMembers.AnyAsync(m => m.ChatId == model.ChatId && m.UserId == userId && m.DeletedAt == null);

            if (!isMember && !isAdmin) return Forbid();

            // التحقق من كتم المستخدم
            var member = await _context.ChatMembers.FirstOrDefaultAsync(m => m.ChatId == model.ChatId && m.UserId == userId);
            if (member != null && member.IsMuted && (member.MutedUntil == null || member.MutedUntil > DateTime.Now))
            {
                return Json(new { success = false, message = "⚠️ تم كتمك في هذه المجموعة ولا يمكنك إرسال رسائل" });
            }

            string attachmentUrl = null;
            if (model.Attachment != null && model.Attachment.Length > 0)
            {
                var uploadsFolder = Path.Combine(_env.WebRootPath, "uploads", "chat");
                if (!Directory.Exists(uploadsFolder)) Directory.CreateDirectory(uploadsFolder);

                var fileName = $"{Guid.NewGuid()}_{Path.GetFileName(model.Attachment.FileName)}";
                var filePath = Path.Combine(uploadsFolder, fileName);
                using (var stream = new FileStream(filePath, FileMode.Create))
                {
                    await model.Attachment.CopyToAsync(stream);
                }
                attachmentUrl = $"/uploads/chat/{fileName}";
            }

            // معالجة @mention
            string processedMessage = model.Message ?? "";
            var mentionedUsers = new List<int>();
            var mentionPattern = new Regex(@"@(\w+)");
            var matches = mentionPattern.Matches(processedMessage);

            foreach (Match match in matches)
            {
                var mentionedUsername = match.Groups[1].Value;
                var mentionedUser = await _context.Users.FirstOrDefaultAsync(u => u.Username == mentionedUsername);
                if (mentionedUser != null)
                {
                    mentionedUsers.Add(mentionedUser.Id);
                    processedMessage = processedMessage.Replace(match.Value, $"<span class='mention' data-userid='{mentionedUser.Id}'>{match.Value}</span>");
                }
            }

            // الحصول على الرد على رسالة إن وجد
            string replyToText = null;
            string replyToSender = null;
            if (model.ReplyToMessageId.HasValue)
            {
                var originalMessage = await _context.ChatMessages
                    .Include(m => m.Sender)
                    .FirstOrDefaultAsync(m => m.Id == model.ReplyToMessageId.Value);
                if (originalMessage != null)
                {
                    replyToText = originalMessage.Message?.Length > 100 ?
                        originalMessage.Message.Substring(0, 100) + "..." : originalMessage.Message;
                    replyToSender = originalMessage.Sender?.Username;
                }
            }

            var chatMessage = new ChatMessage
            {
                ChatId = model.ChatId,
                SenderId = userId.Value,
                Message = processedMessage,
                MessageType = model.Attachment != null ? "attachment" : (model.ReplyToMessageId.HasValue ? "reply" : "text"),
                SentAt = DateTime.Now,
                AttachmentUrl = attachmentUrl,
                IsRead = false,
                IsDeleted = false,
                DeletedForEveryone = false,
                ReplyToMessageId = model.ReplyToMessageId,
                ReplyToMessageText = replyToText,
                ReplyToSenderName = replyToSender,
                DeliveryStatus = "pending"
            };

            _context.ChatMessages.Add(chatMessage);
            await _context.SaveChangesAsync();

            chatMessage.DeliveryStatus = "sent";
            await _context.SaveChangesAsync();

            var chat = await _context.Chats.FindAsync(model.ChatId);
            var sender = await _context.Users.FindAsync(userId.Value);

            var messageData = new
            {
                id = chatMessage.Id,
                chatId = model.ChatId,
                message = chatMessage.Message,
                senderId = userId,
                senderName = GetCurrentUsername(),
                sentAt = chatMessage.SentAt,
                attachmentUrl = attachmentUrl,
                messageType = chatMessage.MessageType,
                chatName = chat?.Name ?? GetCurrentUsername(),
                isRead = false,
                replyToMessageId = chatMessage.ReplyToMessageId,
                replyToMessageText = chatMessage.ReplyToMessageText,
                replyToSenderName = chatMessage.ReplyToSenderName,
                mentions = mentionedUsers,
                deliveryStatus = "sent"
            };

            foreach (var mentionedId in mentionedUsers)
            {
                await _notificationService.SendNotification(
                    mentionedId,
                    "📢 تم ذكرك في رسالة",
                    $"{GetCurrentUsername()} أشار إليك في محادثة: {processedMessage.Substring(0, Math.Min(processedMessage.Length, 100))}",
                    NotificationType.Info,
                    $"/Chat/Index?chatId={model.ChatId}",
                    NotificationPriority.High
                );
            }

            var receiverIds = await _context.ChatMembers
                .Where(m => m.ChatId == model.ChatId && m.UserId != userId && m.DeletedAt == null)
                .Select(m => m.UserId)
                .ToListAsync();

            await _hubContext.Clients.Group($"chat_{model.ChatId}").SendAsync("receivemessage", messageData);

            foreach (var receiverId in receiverIds)
            {
                var messagePreview = processedMessage?.Length > 50 ? processedMessage.Substring(0, 50) + "..." : processedMessage ?? "رسالة";
                var chatContext = chat?.Type == ChatType.Private ? "" : $"في مجموعة {chat?.Name}: ";

                await _notificationService.SendNewChatMessageNotification(
                    receiverId,
                    model.ChatId,
                    GetCurrentUsername(),
                    chatContext + messagePreview,
                    chat?.Name ?? GetCurrentUsername()
                );
            }

            return Json(new { success = true, message = messageData });
        }

        // ========== حذف رسالة ==========
        [HttpPost]
        public async Task<IActionResult> DeleteMessage([FromBody] DeleteMessageViewModel model)
        {
            var userId = GetCurrentUserId();
            if (userId == null) return Unauthorized();

            var message = await _context.ChatMessages
                .Include(m => m.Chat)
                .FirstOrDefaultAsync(m => m.Id == model.MessageId);

            if (message == null) return Json(new { success = false, message = "الرسالة غير موجودة" });

            var isAdmin = await IsCurrentUserAdminFromDb();
            var isSender = message.SenderId == userId;

            if (model.ForEveryone)
            {
                if (!isAdmin && !isSender)
                    return Json(new { success = false, message = "ليس لديك صلاحية لحذف هذه الرسالة للجميع" });

                if (!string.IsNullOrEmpty(message.AttachmentUrl))
                {
                    var filePath = Path.Combine(_env.WebRootPath, message.AttachmentUrl.TrimStart('/'));
                    if (System.IO.File.Exists(filePath)) { try { System.IO.File.Delete(filePath); } catch { } }
                }
                if (!string.IsNullOrEmpty(message.VoiceNoteUrl))
                {
                    var filePath = Path.Combine(_env.WebRootPath, message.VoiceNoteUrl.TrimStart('/'));
                    if (System.IO.File.Exists(filePath)) { try { System.IO.File.Delete(filePath); } catch { } }
                }

                message.IsDeleted = true;
                message.DeletedForEveryone = true;
                message.Message = "تم حذف هذه الرسالة";
                message.AttachmentUrl = null;
                message.VoiceNoteUrl = null;
                await _context.SaveChangesAsync();

                await _hubContext.Clients.Group($"chat_{message.ChatId}").SendAsync("messagedeleted", message.Id, message.ChatId);

                return Json(new { success = true, message = "تم حذف الرسالة للجميع" });
            }
            else
            {
                message.DeletedByUserId = userId;
                message.DeletedAtLocal = DateTime.Now;
                await _context.SaveChangesAsync();

                await _hubContext.Clients.Group($"chat_{message.ChatId}").SendAsync("messagedeletedlocal", message.Id);

                return Json(new { success = true, message = "تم حذف الرسالة من جهازك فقط" });
            }
        }

        // ========== حذف محادثة ==========
        [HttpPost]
        public async Task<IActionResult> DeleteChat([FromBody] int chatId)
        {
            var userId = GetCurrentUserId();
            if (userId == null) return Unauthorized();

            var isAdmin = await IsCurrentUserAdminFromDb();
            var chat = await _context.Chats
                .Include(c => c.Members)
                .Include(c => c.Messages)
                .FirstOrDefaultAsync(c => c.Id == chatId);

            if (chat == null) return Json(new { success = false, message = "المحادثة غير موجودة" });

            var isMember = chat.Members.Any(m => m.UserId == userId && m.DeletedAt == null);

            if (!isMember && !isAdmin) return Forbid();

            if (isAdmin)
            {
                foreach (var msg in chat.Messages)
                {
                    if (!string.IsNullOrEmpty(msg.AttachmentUrl))
                    {
                        var filePath = Path.Combine(_env.WebRootPath, msg.AttachmentUrl.TrimStart('/'));
                        if (System.IO.File.Exists(filePath)) { try { System.IO.File.Delete(filePath); } catch { } }
                    }
                    if (!string.IsNullOrEmpty(msg.VoiceNoteUrl))
                    {
                        var filePath = Path.Combine(_env.WebRootPath, msg.VoiceNoteUrl.TrimStart('/'));
                        if (System.IO.File.Exists(filePath)) { try { System.IO.File.Delete(filePath); } catch { } }
                    }
                }

                _context.ChatMessages.RemoveRange(chat.Messages);
                _context.ChatMembers.RemoveRange(chat.Members);
                _context.Chats.Remove(chat);
                await _context.SaveChangesAsync();

                await _hubContext.Clients.Group($"chat_{chatId}").SendAsync("chatdeleted", chatId);

                return Json(new { success = true, message = "تم حذف المحادثة نهائياً للجميع" });
            }
            else
            {
                var member = chat.Members.FirstOrDefault(m => m.UserId == userId);
                if (member != null)
                {
                    member.DeletedAt = DateTime.Now;
                    member.DeletedBy = userId;
                    await _context.SaveChangesAsync();
                }

                await _hubContext.Clients.Group($"chat_{chatId}").SendAsync("chatdeletedlocal", chatId);

                return Json(new { success = true, message = "تم حذف المحادثة من جهازك فقط" });
            }
        }

        // ========== سحب رسالة ==========
        [HttpPost]
        public async Task<IActionResult> RecallMessage([FromBody] RecallMessageViewModel model)
        {
            var userId = GetCurrentUserId();
            if (userId == null) return Unauthorized();

            var message = await _context.ChatMessages
                .Include(m => m.Sender)
                .FirstOrDefaultAsync(m => m.Id == model.MessageId);

            if (message == null) return Json(new { success = false, message = "الرسالة غير موجودة" });
            if (message.SenderId != userId) return Json(new { success = false, message = "لا يمكنك سحب رسالة ليست لك" });

            var timeSinceSent = DateTime.Now - message.SentAt;
            if (timeSinceSent.TotalMinutes > 5)
            {
                return Json(new { success = false, message = "لا يمكن سحب الرسالة بعد مرور 5 دقائق من إرسالها" });
            }

            message.IsDeleted = true;
            message.DeletedForEveryone = true;
            message.Message = "تم سحب هذه الرسالة";
            await _context.SaveChangesAsync();

            await _hubContext.Clients.Group($"chat_{message.ChatId}").SendAsync("messagerecalled", message.Id, userId);

            return Json(new { success = true, message = "تم سحب الرسالة بنجاح" });
        }

        // ========== تعليم الرسائل كمقروءة ==========
        [HttpPost]
        public async Task<IActionResult> MarkAsRead(int chatId)
        {
            var userId = GetCurrentUserId();
            if (userId == null) return Unauthorized();

            var messages = await _context.ChatMessages
                .Where(m => m.ChatId == chatId && !m.IsRead && m.SenderId != userId)
                .ToListAsync();

            if (messages.Any())
            {
                foreach (var msg in messages)
                {
                    msg.IsRead = true;
                    msg.ReadAt = DateTime.Now;
                }
                await _context.SaveChangesAsync();

                await _hubContext.Clients.Group($"chat_{chatId}").SendAsync("messagesread", chatId, userId.Value);
            }

            return Json(new { success = true });
        }

        // ========== إضافة رد فعل ==========
        [HttpPost]
        public async Task<IActionResult> AddReaction([FromBody] AddReactionRequest request)
        {
            var userId = GetCurrentUserId();
            if (userId == null) return Unauthorized();

            await _hubContext.Clients.Group($"chat_{request.ChatId}").SendAsync("reactionadded", request.MessageId, userId.Value, request.Reaction);

            return Json(new { success = true });
        }

        // ========== تثبيت محادثة ==========
        [HttpPost]
        public async Task<IActionResult> TogglePinChat([FromBody] int chatId)
        {
            var userId = GetCurrentUserId();
            if (userId == null) return Unauthorized();

            var member = await _context.ChatMembers
                .FirstOrDefaultAsync(m => m.ChatId == chatId && m.UserId == userId);

            if (member == null) return Json(new { success = false });

            member.IsPinned = !member.IsPinned;
            await _context.SaveChangesAsync();

            return Json(new { success = true, isPinned = member.IsPinned });
        }

        // ========== تثبيت رسالة ==========
        [HttpPost]
        public async Task<IActionResult> PinMessage([FromBody] PinMessageRequest request)
        {
            var userId = GetCurrentUserId();
            if (userId == null) return Unauthorized();

            var isAdmin = await IsCurrentUserAdminFromDb();
            var isMember = await _context.ChatMembers.AnyAsync(m => m.ChatId == request.ChatId && m.UserId == userId);

            if (!isMember && !isAdmin) return Forbid();

            var message = await _context.ChatMessages
                .Include(m => m.Sender)
                .FirstOrDefaultAsync(m => m.Id == request.MessageId && m.ChatId == request.ChatId);

            if (message == null) return Json(new { success = false, message = "الرسالة غير موجودة" });

            var chat = await _context.Chats.FindAsync(request.ChatId);
            if (chat != null)
            {
                chat.PinnedMessageId = request.MessageId;
                chat.PinnedMessageText = message.Message?.Length > 200 ? message.Message.Substring(0, 200) + "..." : message.Message;
                chat.PinnedMessageSender = message.Sender?.Username;
                chat.PinnedMessageAt = DateTime.Now;
                await _context.SaveChangesAsync();

                await _hubContext.Clients.Group($"chat_{request.ChatId}").SendAsync("messagepinned", request.MessageId, chat.PinnedMessageText, chat.PinnedMessageSender);
            }

            return Json(new { success = true, message = "تم تثبيت الرسالة بنجاح" });
        }

        // ========== إلغاء تثبيت الرسالة ==========
        [HttpPost]
        public async Task<IActionResult> UnpinMessage([FromBody] int chatId)
        {
            var userId = GetCurrentUserId();
            if (userId == null) return Unauthorized();

            var isAdmin = await IsCurrentUserAdminFromDb();
            var isMember = await _context.ChatMembers.AnyAsync(m => m.ChatId == chatId && m.UserId == userId);

            if (!isMember && !isAdmin) return Forbid();

            var chat = await _context.Chats.FindAsync(chatId);
            if (chat != null)
            {
                chat.PinnedMessageId = null;
                chat.PinnedMessageText = null;
                chat.PinnedMessageSender = null;
                chat.PinnedMessageAt = null;
                await _context.SaveChangesAsync();

                await _hubContext.Clients.Group($"chat_{chatId}").SendAsync("messageunpinned", chatId);
            }

            return Json(new { success = true, message = "تم إلغاء تثبيت الرسالة" });
        }

        // ========== كتم مستخدم ==========
        [HttpPost]
        public async Task<IActionResult> MuteUser([FromBody] MuteUserRequest request)
        {
            var userId = GetCurrentUserId();
            if (userId == null) return Unauthorized();

            var isAdmin = await IsCurrentUserAdminFromDb();
            if (!isAdmin) return Forbid();

            var member = await _context.ChatMembers
                .FirstOrDefaultAsync(m => m.ChatId == request.ChatId && m.UserId == request.TargetUserId);

            if (member == null) return Json(new { success = false, message = "العضو غير موجود" });

            member.IsMuted = true;
            member.MutedUntil = request.DurationMinutes.HasValue ? DateTime.Now.AddMinutes(request.DurationMinutes.Value) : null;
            await _context.SaveChangesAsync();

            await _hubContext.Clients.Group($"chat_{request.ChatId}").SendAsync("usermuted", request.TargetUserId, request.DurationMinutes);

            return Json(new { success = true, message = "تم كتم العضو بنجاح" });
        }

        // ========== إلغاء كتم مستخدم ==========
        [HttpPost]
        public async Task<IActionResult> UnmuteUser([FromBody] UnmuteUserRequest request)
        {
            var userId = GetCurrentUserId();
            if (userId == null) return Unauthorized();

            var isAdmin = await IsCurrentUserAdminFromDb();
            if (!isAdmin) return Forbid();

            var member = await _context.ChatMembers
                .FirstOrDefaultAsync(m => m.ChatId == request.ChatId && m.UserId == request.TargetUserId);

            if (member == null) return Json(new { success = false, message = "العضو غير موجود" });

            member.IsMuted = false;
            member.MutedUntil = null;
            await _context.SaveChangesAsync();

            await _hubContext.Clients.Group($"chat_{request.ChatId}").SendAsync("userunmuted", request.TargetUserId);

            return Json(new { success = true, message = "تم إلغاء كتم العضو بنجاح" });
        }

        // ========== مغادرة المجموعة ==========
        [HttpPost]
        public async Task<IActionResult> LeaveGroup([FromBody] int chatId)
        {
            var userId = GetCurrentUserId();
            if (userId == null) return Unauthorized();

            var member = await _context.ChatMembers
                .FirstOrDefaultAsync(m => m.ChatId == chatId && m.UserId == userId);

            if (member == null) return Json(new { success = false, message = "لست عضواً في هذه المجموعة" });

            _context.ChatMembers.Remove(member);
            await _context.SaveChangesAsync();

            await _hubContext.Clients.Group($"chat_{chatId}").SendAsync("userleft", chatId, GetCurrentUsername());

            return Json(new { success = true, message = "تم مغادرة المجموعة بنجاح" });
        }

        // ========== إرسال حالة الكتابة ==========
        [HttpPost]
        public async Task<IActionResult> SendTypingStatus(int chatId, bool isTyping)
        {
            var userId = GetCurrentUserId();
            if (userId == null) return Unauthorized();

            var userName = GetCurrentUsername();

            if (isTyping)
            {
                await _hubContext.Clients.Group($"chat_{chatId}").SendAsync("usertyping", chatId, userId.Value, userName);
            }
            else
            {
                await _hubContext.Clients.Group($"chat_{chatId}").SendAsync("userstoptyping", chatId, userId.Value, userName);
            }

            return Json(new { success = true });
        }

        // ========== تحديث حالة المستخدم ==========
        [HttpPost]
        public async Task<IActionResult> UpdateUserStatus(bool isOnline)
        {
            var userId = GetCurrentUserId();
            if (userId == null) return Unauthorized();

            var user = await _context.Users.FindAsync(userId);
            if (user != null)
            {
                user.IsOnline = isOnline;
                if (!isOnline) user.LastActivity = DateTime.Now;
                await _context.SaveChangesAsync();

                await _hubContext.Clients.All.SendAsync("useronlinestatus", userId.Value, isOnline);
            }

            return Json(new { success = true });
        }

        // ========== دوال المكالمات ==========
        [HttpPost]
        public async Task<IActionResult> StartCall([FromBody] StartCallViewModel model)
        {
            var userId = GetCurrentUserId();
            if (userId == null) return Unauthorized();

            var targetUser = await _context.Users.FindAsync(model.TargetUserId);
            if (targetUser == null) return Json(new { success = false, message = "المستخدم غير موجود" });

            if (!targetUser.IsOnline)
            {
                return Json(new { success = false, message = "المستخدم غير متصل حالياً" });
            }

            return Json(new { success = true });
        }

        [HttpPost]
        public async Task<IActionResult> CheckUserOnline([FromBody] int targetUserId)
        {
            var userId = GetCurrentUserId();
            if (userId == null) return Unauthorized();

            var targetUser = await _context.Users.FindAsync(targetUserId);
            if (targetUser == null) return Json(new { online = false });

            return Json(new { online = targetUser.IsOnline });
        }

        // ========== الحصول على الرسائل السريعة ==========
        [HttpGet]
        public async Task<IActionResult> GetQuickReplies()
        {
            var quickReplies = await _context.QuickReplies
                .Where(q => q.IsActive)
                .OrderBy(q => q.Order)
                .Select(q => new { q.Id, q.Text, q.Icon })
                .ToListAsync();

            if (!quickReplies.Any())
            {
                var defaultReplies = new List<object>
                {
                    new { Id = 0, Text = "مرحباً! كيف يمكنني مساعدتك؟", Icon = "👋" },
                    new { Id = 0, Text = "شكراً لتواصلك معنا", Icon = "🙏" },
                    new { Id = 0, Text = "سأتأكد من ذلك وأعود إليك", Icon = "🔍" },
                    new { Id = 0, Text = "هل هناك شيء آخر يمكنني مساعدتك به؟", Icon = "💬" }
                };
                return Json(new { success = true, quickReplies = defaultReplies });
            }

            return Json(new { success = true, quickReplies = quickReplies });
        }

        // ========== كتم إشعارات المحادثة ==========
        [HttpPost]
        public async Task<IActionResult> ToggleMuteChat([FromBody] int chatId)
        {
            var userId = GetCurrentUserId();
            if (userId == null) return Unauthorized();

            var member = await _context.ChatMembers
                .FirstOrDefaultAsync(m => m.ChatId == chatId && m.UserId == userId);

            if (member == null) return Json(new { success = false, message = "المحادثة غير موجودة" });

            member.IsMuted = !member.IsMuted;
            await _context.SaveChangesAsync();

            var message = member.IsMuted ? "تم كتم إشعارات المحادثة" : "تم إلغاء كتم إشعارات المحادثة";
            return Json(new { success = true, message = message });
        }

        // ========== دوال مساعدة ==========
        private async Task<int> GetTotalUnreadCount(int userId)
        {
            return await _context.ChatMessages
                .Include(m => m.Chat)
                .ThenInclude(c => c.Members)
                .Where(m => !m.IsRead && m.SenderId != userId && !m.IsDeleted &&
                    m.DeletedByUserId != userId &&
                    m.Chat.Members.Any(mem => mem.UserId == userId && mem.DeletedAt == null))
                .CountAsync();
        }

        private string GetRelativeTime(DateTime dateTime)
        {
            var diff = DateTime.Now - dateTime;
            if (diff.TotalSeconds < 60) return "منذ لحظات";
            if (diff.TotalMinutes < 60) return $"منذ {Math.Floor(diff.TotalMinutes)} دقيقة";
            if (diff.TotalHours < 24) return $"منذ {Math.Floor(diff.TotalHours)} ساعة";
            if (diff.TotalDays < 7) return $"منذ {Math.Floor(diff.TotalDays)} يوم";
            if (diff.TotalDays < 30) return $"منذ {Math.Floor(diff.TotalDays / 7)} أسبوع";
            return dateTime.ToString("yyyy/MM/dd");
        }
    }

    // ========== ViewModels ==========
    public class ChatUserViewModel
    {
        public int Id { get; set; }
        public string Username { get; set; } = string.Empty;
        public bool IsOnline { get; set; }
        public DateTime? LastActivity { get; set; }
        public bool IsAdmin { get; set; }
        public string Phone { get; set; } = string.Empty;
    }

    public class CreateGroupChatViewModel
    {
        public string Name { get; set; } = string.Empty;
        public List<int> MemberIds { get; set; } = new();
    }

    public class SendMessageViewModel
    {
        public int ChatId { get; set; }
        public string? Message { get; set; }
        public IFormFile? Attachment { get; set; }
        public int? ReplyToMessageId { get; set; }
    }

    public class AddReactionRequest
    {
        public int MessageId { get; set; }
        public int ChatId { get; set; }
        public string Reaction { get; set; } = string.Empty;
    }

    public class PinMessageRequest
    {
        public int MessageId { get; set; }
        public int ChatId { get; set; }
    }

    public class MuteUserRequest
    {
        public int ChatId { get; set; }
        public int TargetUserId { get; set; }
        public int? DurationMinutes { get; set; }
    }

    public class UnmuteUserRequest
    {
        public int ChatId { get; set; }
        public int TargetUserId { get; set; }
    }

    public class DeleteMessageViewModel
    {
        public int MessageId { get; set; }
        public bool ForEveryone { get; set; }
    }

    public class RecallMessageViewModel
    {
        public int MessageId { get; set; }
        public string? Reason { get; set; }
    }

    public class StartCallViewModel
    {
        public int TargetUserId { get; set; }
        public string CallType { get; set; } = "audio";
    }
}