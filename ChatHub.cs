using Microsoft.AspNetCore.SignalR;
using Microsoft.EntityFrameworkCore;
using MobileShopSystem.Data;
using MobileShopSystem.Models;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;

namespace MobileShopSystem.Hubs
{
    public class ChatHub : Hub
    {
        private readonly AppDbContext _context;
        private readonly IHttpContextAccessor _httpContextAccessor;
        private static readonly Dictionary<string, string> _userToConnectionId = new();
        private static readonly Dictionary<string, string> _connectionIdToUser = new();

        public ChatHub(AppDbContext context, IHttpContextAccessor httpContextAccessor)
        {
            _context = context;
            _httpContextAccessor = httpContextAccessor;
        }

        private int? GetCurrentUserId()
        {
            return _httpContextAccessor.HttpContext?.Session.GetInt32("UserId");
        }

        private string GetCurrentUsername()
        {
            return _httpContextAccessor.HttpContext?.Session.GetString("Username") ?? "Unknown";
        }

        public override async Task OnConnectedAsync()
        {
            var userId = GetCurrentUserId();
            if (userId.HasValue)
            {
                var userIdStr = userId.Value.ToString();
                var connectionId = Context.ConnectionId;

                _userToConnectionId[userIdStr] = connectionId;
                _connectionIdToUser[connectionId] = userIdStr;

                try
                {
                    var user = await _context.Users.FindAsync(userId.Value);
                    if (user != null)
                    {
                        user.IsOnline = true;
                        user.LastActivity = DateTime.Now;
                        await _context.SaveChangesAsync();
                    }
                }
                catch (Exception ex)
                {
                    Console.WriteLine($"Error updating user status: {ex.Message}");
                }

                await Clients.All.SendAsync("useronlinestatus", userId.Value, true);
                Console.WriteLine($"✅ User {userId.Value} connected");
            }

            await base.OnConnectedAsync();
        }

        public override async Task OnDisconnectedAsync(Exception? exception)
        {
            var userId = GetCurrentUserId();
            if (userId.HasValue)
            {
                var userIdStr = userId.Value.ToString();
                var connectionId = Context.ConnectionId;

                _userToConnectionId.Remove(userIdStr);
                _connectionIdToUser.Remove(connectionId);

                try
                {
                    var user = await _context.Users.FindAsync(userId.Value);
                    if (user != null)
                    {
                        user.IsOnline = false;
                        user.LastActivity = DateTime.Now;
                        await _context.SaveChangesAsync();
                    }
                }
                catch (Exception ex)
                {
                    Console.WriteLine($"Error updating user status: {ex.Message}");
                }

                await Clients.All.SendAsync("useronlinestatus", userId.Value, false);
                Console.WriteLine($"❌ User {userId.Value} disconnected");
            }

            await base.OnDisconnectedAsync(exception);
        }

        public async Task JoinChat(int chatId)
        {
            await Groups.AddToGroupAsync(Context.ConnectionId, $"chat_{chatId}");
        }

        public async Task LeaveChat(int chatId)
        {
            await Groups.RemoveFromGroupAsync(Context.ConnectionId, $"chat_{chatId}");
        }

        public async Task SendMessage(int chatId, int senderId, string message, string? attachmentUrl = null, int? replyToId = null)
        {
            try
            {
                var sender = await _context.Users.FindAsync(senderId);
                var chat = await _context.Chats.FindAsync(chatId);

                string replyToText = null;
                string replyToSender = null;

                if (replyToId.HasValue)
                {
                    var originalMessage = await _context.ChatMessages
                        .Include(m => m.Sender)
                        .FirstOrDefaultAsync(m => m.Id == replyToId.Value);
                    if (originalMessage != null)
                    {
                        replyToText = originalMessage.Message?.Length > 100 ?
                            originalMessage.Message.Substring(0, 100) + "..." : originalMessage.Message;
                        replyToSender = originalMessage.Sender?.Username;
                    }
                }

                var chatMessage = new ChatMessage
                {
                    ChatId = chatId,
                    SenderId = senderId,
                    Message = message ?? "",
                    MessageType = attachmentUrl != null ? "attachment" : (replyToId.HasValue ? "reply" : "text"),
                    SentAt = DateTime.Now,
                    AttachmentUrl = attachmentUrl,
                    IsRead = false,
                    IsDelivered = false,
                    IsDeleted = false,
                    DeletedForEveryone = false,
                    ReplyToMessageId = replyToId,
                    ReplyToMessageText = replyToText,
                    ReplyToSenderName = replyToSender,
                    DeliveryStatus = "sent"
                };

                _context.ChatMessages.Add(chatMessage);
                await _context.SaveChangesAsync();

                var messageData = new
                {
                    id = chatMessage.Id,
                    chatId = chatMessage.ChatId,
                    message = chatMessage.Message,
                    senderId = chatMessage.SenderId,
                    senderName = sender?.Username ?? "Unknown",
                    sentAt = chatMessage.SentAt,
                    attachmentUrl = chatMessage.AttachmentUrl,
                    messageType = chatMessage.MessageType,
                    isRead = false,
                    isDelivered = false,
                    replyToMessageId = chatMessage.ReplyToMessageId,
                    replyToMessageText = chatMessage.ReplyToMessageText,
                    replyToSenderName = chatMessage.ReplyToSenderName,
                    deliveryStatus = "sent"
                };

                await Clients.Group($"chat_{chatId}").SendAsync("receivemessage", messageData);
            }
            catch (Exception ex)
            {
                Console.WriteLine($"Error sending message: {ex.Message}");
                await Clients.Client(Context.ConnectionId).SendAsync("messageerror", "حدث خطأ في إرسال الرسالة");
            }
        }

        // ==================== دوال المكالمات ====================

        public async Task offercall(int targetUserId, object offer, string callType)
        {
            var callerId = GetCurrentUserId();
            if (!callerId.HasValue) return;

            var caller = await _context.Users.FindAsync(callerId.Value);
            var targetConnectionId = GetConnectionId(targetUserId);

            Console.WriteLine($"📞 offercall: Caller={callerId}, Target={targetUserId}, Connection={targetConnectionId}, Type={callType}");

            if (targetConnectionId != null)
            {
                await Clients.Client(targetConnectionId).SendAsync("incomingcall", callerId.Value, caller?.Username, offer, callType, DateTime.Now.Ticks.ToString());
            }
            else
            {
                await Clients.Client(Context.ConnectionId).SendAsync("callerror", "المستخدم غير متصل حالياً");
            }
        }

        public async Task answercall(int targetUserId, object answer)
        {
            var targetConnectionId = GetConnectionId(targetUserId);
            if (targetConnectionId != null)
            {
                await Clients.Client(targetConnectionId).SendAsync("callaccepted", answer);
            }
        }

        public async Task rejectcall(int targetUserId, string callId)
        {
            var targetConnectionId = GetConnectionId(targetUserId);
            if (targetConnectionId != null)
            {
                await Clients.Client(targetConnectionId).SendAsync("callrejected");
            }
        }

        public async Task busycall(int targetUserId, string callId)
        {
            var targetConnectionId = GetConnectionId(targetUserId);
            if (targetConnectionId != null)
            {
                await Clients.Client(targetConnectionId).SendAsync("callbusy");
            }
        }

        public async Task endcall(int targetUserId)
        {
            var userId = GetCurrentUserId();
            if (!userId.HasValue) return;

            var targetConnectionId = GetConnectionId(targetUserId);
            var callerConnectionId = GetConnectionId(userId.Value);

            if (targetConnectionId != null)
            {
                await Clients.Client(targetConnectionId).SendAsync("callended");
            }

            if (callerConnectionId != null)
            {
                await Clients.Client(callerConnectionId).SendAsync("callended");
            }
        }

        public async Task icecandidate(int targetUserId, object candidate)
        {
            var targetConnectionId = GetConnectionId(targetUserId);
            if (targetConnectionId != null)
            {
                await Clients.Client(targetConnectionId).SendAsync("receiveicecandidate", candidate);
            }
        }

        public async Task togglemute(int targetUserId, bool isMuted)
        {
            var userId = GetCurrentUserId();
            if (!userId.HasValue) return;

            var targetConnectionId = GetConnectionId(targetUserId);
            if (targetConnectionId != null)
            {
                await Clients.Client(targetConnectionId).SendAsync("mutestatus", userId.Value, isMuted);
            }
        }

        public async Task togglevideo(int targetUserId, bool isVideoOn)
        {
            var userId = GetCurrentUserId();
            if (!userId.HasValue) return;

            var targetConnectionId = GetConnectionId(targetUserId);
            if (targetConnectionId != null)
            {
                await Clients.Client(targetConnectionId).SendAsync("videostatus", userId.Value, isVideoOn);
            }
        }

        public async Task sendtypingstatus(int chatId, bool isTyping)
        {
            var userId = GetCurrentUserId();
            if (!userId.HasValue) return;

            var userName = GetCurrentUsername();

            if (isTyping)
            {
                await Clients.Group($"chat_{chatId}").SendAsync("usertyping", chatId, userId.Value, userName);
            }
            else
            {
                await Clients.Group($"chat_{chatId}").SendAsync("userstoptyping", chatId, userId.Value, userName);
            }
        }

        private string? GetConnectionId(int userId)
        {
            _userToConnectionId.TryGetValue(userId.ToString(), out var connectionId);
            return connectionId;
        }
    }
}