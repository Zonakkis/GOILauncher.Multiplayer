using System;

namespace GOILauncher.Multiplayer.Client.Models
{
    public class Message
    {
        public MessageType Type { get; }
        public ChatMessageKind Kind { get; }
        public string Sender { get; }
        public string Content { get; }
        public string Arg0 { get; }
        public DateTime DateTime { get; }

        public Message(MessageType type, string sender, string content)
            : this(type, sender, content, DateTime.Now)
        {
        }

        public Message(MessageType type, string sender, string content, DateTime timestamp)
            : this(type, ChatMessageKind.Text, sender, content, null, timestamp)
        {
        }

        private Message(
            MessageType type,
            ChatMessageKind kind,
            string sender,
            string content,
            string arg0,
            DateTime timestamp)
        {
            Type = type;
            Kind = kind;
            Sender = sender ?? string.Empty;
            Content = content ?? string.Empty;
            Arg0 = arg0;
            DateTime = timestamp;
        }

        public static Message Structured(
            MessageType type,
            ChatMessageKind kind,
            string arg0 = null,
            DateTime? timestamp = null)
        {
            return new Message(
                type,
                kind,
                string.Empty,
                string.Empty,
                arg0,
                timestamp ?? DateTime.Now);
        }
    }
}
