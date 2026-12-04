using Content.Server.Language;
using Content.Shared.Language;
using Content.Shared.Speech;
using Content.Server._ReclamationProject.Blindness;
using Content.Shared._ReclamationProject.Blindness;
using System.Linq;
using Content.Shared.Chat;
using Content.Shared.Database;
using Content.Shared.IdentityManagement;
using Content.Shared.Radio;
using Robust.Shared.Network;
using Robust.Shared.Player;
using Robust.Shared.Random;
using Robust.Shared.Utility;

namespace Content.Server.Chat.Systems;

public sealed partial class ChatSystem
{
    [Dependency] private LanguageSystem _languages = default!;

    private string WrapLanguage(string wrap, InGameICChatType type, string name, string text,
        LanguagePrototype language, SpeechVerbPrototype speech, string verb)
    {
        var style = language.SpeechOverride;
        var content = FormattedMessage.EscapeText(text);
        if (language.IsVisibleLanguage)
            content = Loc.GetString("chat-manager-language-prefix", ("language", language.ChatName)) + content;
        if (style.Color is {} color && language.ID != "English")
            content = $"[color={color.ToHex()}]{content}[/color]";
        return Loc.GetString(style.MessageWrapOverrides.GetValueOrDefault(type, wrap),
            ("entityName", name), ("verb", verb), ("message", content),
            ("fontType", style.FontId ?? speech.FontId), ("fontSize", style.FontSize ?? speech.FontSize),
            ("color", style.Color ?? Color.White));
    }

    private string LanguageVerb(LanguagePrototype language, SpeechVerbPrototype speech) =>
        language.SpeechOverride.SpeechVerbOverrides is { Count: > 0 } verbs
            ? Loc.GetString(_random.Pick(verbs))
            : Loc.GetString(_random.Pick(speech.SpeechVerbStrings));

    private void SendEntitySpeak(
        EntityUid source,
        string originalMessage,
        ChatTransmitRange range,
        string? nameOverride,
        bool hideLog,
        bool ignoreActionBlocker,
        LanguagePrototype language
        )
    {
        if (!ignoreActionBlocker && !(language.SpeechOverride.RequireSpeech ? _actionBlocker.CanSpeak(source) : _actionBlocker.CanEmote(source)))
            return;

        var message = language.SpeechOverride.RequireSpeech ? TransformSpeech(source, originalMessage) : originalMessage;

        if (message.Length == 0)
            return;

        var speech = GetSpeechVerb(source, message);

        // get the entity's apparent name (if no override provided).
        string name;
        if (nameOverride != null)
        {
            name = nameOverride;
        }
        else
        {
            var nameEv = new TransformSpeakerNameEvent(source, Name(source));
            RaiseLocalEvent(source, nameEv);
            name = nameEv.VoiceName;
            // Check for a speech verb override
            if (nameEv.SpeechVerb != null && ProtoMan.Resolve(nameEv.SpeechVerb, out var proto))
                speech = proto;
        }

        var messageName = ChatNameLinks ? $"[textlink=\"{FormattedMessage.EscapeStringParameter(name)}\" entity=\"{GetNetEntity(source)}\" entitynamecolor=\"true\"]" : FormattedMessage.EscapeText(name);

        var wrap = speech.Bold ? "chat-manager-entity-say-bold-wrap-message" : "chat-manager-entity-say-wrap-message";
        var verb = LanguageVerb(language, speech);
        var wrappedMessage = WrapLanguage(wrap, InGameICChatType.Speak, messageName, message, language, speech, verb);
        var obscured = _languages.ObfuscateSpeech(message, language);
        var wrappedObscured = WrapLanguage(wrap, InGameICChatType.Speak, messageName, obscured, language, speech, verb);
        SendInVoiceRange(ChatChannel.Local, message, wrappedMessage, source, range,
            language: language, obscured: obscured, wrappedObscured: wrappedObscured, speakerName: name);
        if (language.SpeechOverride.RequireSpeech && originalMessage.TrimEnd().EndsWith("!!", StringComparison.Ordinal))
            RaiseLocalEvent(new LoudVoiceEvent(source, LoudVoiceEvent.YellRange));

        var ev = new EntitySpokeEvent(source, message, null, null, language);
        if (language.SpeechOverride.RequireSpeech)
            RaiseLocalEvent(source, ev, true);

        // To avoid logging any messages sent by entities that are not players, like vendors, cloning, etc.
        // Also doesn't log if hideLog is true.
        if (!HasComp<ActorComponent>(source) || hideLog)
            return;

        if (originalMessage == message)
        {
            if (name != Name(source))
                _adminLogger.Add(LogType.Chat, LogImpact.Low, $"Say from {source} as {name}: {originalMessage}.");
            else
                _adminLogger.Add(LogType.Chat, LogImpact.Low, $"Say from {source}: {originalMessage}.");
        }
        else
        {
            if (name != Name(source))
                _adminLogger.Add(LogType.Chat, LogImpact.Low,
                    $"Say from {source} as {name}, original: {originalMessage}, transformed: {message}.");
            else
                _adminLogger.Add(LogType.Chat, LogImpact.Low,
                    $"Say from {source}, original: {originalMessage}, transformed: {message}.");
        }
    }

    private void SendEntityWhisper(
        EntityUid source,
        string originalMessage,
        ChatTransmitRange range,
        RadioChannelPrototype? channel,
        string? nameOverride,
        bool hideLog,
        bool ignoreActionBlocker,
        LanguagePrototype language
        )
    {
        if (!ignoreActionBlocker && !(language.SpeechOverride.RequireSpeech ? _actionBlocker.CanSpeak(source) : _actionBlocker.CanEmote(source)))
            return;

        var message = FormattedMessage.RemoveMarkupOrThrow(originalMessage);
        if (language.SpeechOverride.RequireSpeech)
            message = TransformSpeech(source, message);
        if (message.Length == 0)
            return;

        var obfuscatedMessage = ObfuscateMessageReadability(message, 0.2f);

        // get the entity's name by visual identity (if no override provided).
        string nameIdentity = FormattedMessage.EscapeText(nameOverride ?? Identity.Name(source, EntityManager));
        // get the entity's name by voice (if no override provided).
        string name;
        if (nameOverride != null)
        {
            name = nameOverride;
        }
        else
        {
            var nameEv = new TransformSpeakerNameEvent(source, Name(source));
            RaiseLocalEvent(source, nameEv);
            name = nameEv.VoiceName;
        }
        name = FormattedMessage.EscapeText(name);

        var speech = GetSpeechVerb(source, message);
        var verb = LanguageVerb(language, speech);
        const string known = "chat-manager-entity-whisper-wrap-message";
        const string unknown = "chat-manager-entity-whisper-unknown-wrap-message";
        var obscured = _languages.ObfuscateSpeech(message, language);
        var muffledObscured = ObfuscateMessageReadability(obscured, 0.2f);
        var wrappedMessage = WrapLanguage(known, InGameICChatType.Whisper, name, message, language, speech, verb);
        foreach (var (session, data) in GetRecipients(source, WhisperMuffledRange,
                     language.SpeechOverride.RequireSpeech ? BlindConcentrationSystem.WhisperRange : 0f))
        {
            if (session.AttachedEntity is not {} listener || MessageRangeCheck(session, data, range) != MessageRangeCheckResult.Full)
                continue;

            var visible = _examineSystem.InRangeUnOccluded(source, listener, WhisperMuffledRange);
            if (!language.SpeechOverride.RequireSpeech && !data.Observer && source != listener &&
                (!visible || TryComp<Content.Shared.Eye.Blinding.Components.BlindableComponent>(listener, out var eyes) && eyes.IsBlind))
                continue;

            var understands = data.Observer || _languages.CanUnderstand(listener, language.ID);
            var clear = data.Range <= WhisperClearRange || data.Observer || language.SpeechOverride.RequireSpeech && data.FocusedHearing;
            var text = clear ? (understands ? message : obscured) : (understands ? obfuscatedMessage : muffledObscured);
            var identifiable = clear || visible;
            var wrapped = WrapLanguage(identifiable ? known : unknown, InGameICChatType.Whisper,
                clear ? name : visible ? nameIdentity : string.Empty, text, language, speech, verb);
            _chatManager.ChatMessageToOne(ChatChannel.Whisper, text, wrapped, source, false, session.Channel);
        }

        _replay.RecordServerMessage(new ChatMessage(ChatChannel.Whisper, message, wrappedMessage, GetNetEntity(source), null, MessageRangeHideChatForReplay(range)));

        var ev = new EntitySpokeEvent(source, message, channel, obfuscatedMessage, language);
        if (language.SpeechOverride.RequireSpeech)
            RaiseLocalEvent(source, ev, true);
        if (!hideLog)
            if (originalMessage == message)
            {
                if (name != Name(source))
                    _adminLogger.Add(LogType.Chat, LogImpact.Low, $"Whisper from {source} as {name}: {originalMessage}.");
                else
                    _adminLogger.Add(LogType.Chat, LogImpact.Low, $"Whisper from {source}: {originalMessage}.");
            }
            else
            {
                if (name != Name(source))
                    _adminLogger.Add(LogType.Chat, LogImpact.Low,
                    $"Whisper from {source} as {name}, original: {originalMessage}, transformed: {message}.");
                else
                    _adminLogger.Add(LogType.Chat, LogImpact.Low,
                    $"Whisper from {source}, original: {originalMessage}, transformed: {message}.");
            }
    }

    protected override void SendEntityEmote(
        EntityUid source,
        string action,
        ChatTransmitRange range,
        string? nameOverride,
        bool hideLog = false,
        bool checkEmote = true,
        bool ignoreActionBlocker = false,
        NetUserId? author = null
        )
    {
        if (!_actionBlocker.CanEmote(source) && !ignoreActionBlocker)
            return;

        // get the entity's apparent name (if no override provided).
        var ent = Identity.Entity(source, EntityManager);
        string name = FormattedMessage.EscapeText(nameOverride ?? Name(ent));

        // Emotes use Identity.Name, since it doesn't actually involve your voice at all.
        var wrappedMessage = Loc.GetString("chat-manager-entity-me-wrap-message",
            ("entityName", name),
            ("entity", ent),
            ("message", FormattedMessage.RemoveMarkupOrThrow(action)));

        if (checkEmote &&
            !TryEmoteChatInput(source, action))
            return;

        SendInVoiceRange(ChatChannel.Emotes, action, wrappedMessage, source, range, author);
        if (!hideLog)
            if (name != Name(source))
                _adminLogger.Add(LogType.Chat, LogImpact.Low, $"Emote from {source} as {name}: {action}");
            else
                _adminLogger.Add(LogType.Chat, LogImpact.Low, $"Emote from {source}: {action}");
    }

    // ReSharper disable once InconsistentNaming
    private void SendLOOC(EntityUid source, ICommonSession player, string message, bool hideChat)
    {
        var name = FormattedMessage.EscapeText(Identity.Name(source, EntityManager));
        name = ChatNameLinks ? $"[textlink=\"{FormattedMessage.EscapeStringParameter(name)}\" entity=\"{GetNetEntity(source)}\" color=\"{ChatChannel.LOOC.TextColor().ToHex()}\"]": FormattedMessage.EscapeText(name);
        if (_adminManager.IsAdmin(player))
        {
            if (!_adminLoocEnabled) return;
        }
        else if (!_loocEnabled) return;

        // If crit player LOOC is disabled, don't send the message at all.
        if (!_critLoocEnabled && _mobStateSystem.IsCritical(source))
            return;

        var wrappedMessage = Loc.GetString("chat-manager-entity-looc-wrap-message",
            ("entityName", name),
            ("message", FormattedMessage.EscapeText(message)));

        SendInVoiceRange(ChatChannel.LOOC, message, wrappedMessage, source, hideChat ? ChatTransmitRange.HideChat : ChatTransmitRange.Normal, player.UserId);
        _adminLogger.Add(LogType.Chat, LogImpact.Low, $"LOOC from {source}: {message}");
    }

    private void SendDeadChat(EntityUid source, ICommonSession player, string message, bool hideChat)
    {
        if (!_adminManager.IsAdmin(player) && !_deadChatEnabled)
            return;

        var clients = GetDeadChatClients();
        string wrappedMessage;
        if (_adminManager.IsAdmin(player))
        {
            var userName = ChatNameLinks ? $"[textlink=\"{FormattedMessage.EscapeStringParameter(player.Channel.UserName)}\" entity=\"{GetNetEntity(source)}\" color=\"{ChatChannel.Dead.TextColor().ToHex()}\"]" : FormattedMessage.EscapeText(player.Channel.UserName);
            wrappedMessage = Loc.GetString("chat-manager-send-admin-dead-chat-wrap-message",
                ("adminChannelName", Loc.GetString("chat-manager-admin-channel-name")),
                ("userName", (userName)),
                ("message", FormattedMessage.EscapeText(message)));
            _adminLogger.Add(LogType.Chat, LogImpact.Low, $"Admin dead chat from {source}: {message}");
        }
        else
        {
            var playerName = ChatNameLinks ? $"[textlink=\"{FormattedMessage.EscapeStringParameter(Name(source))}\" entity=\"{GetNetEntity(source)}\" color=\"{ChatChannel.Dead.TextColor().ToHex()}\"]" : FormattedMessage.EscapeText(Name(source));
            wrappedMessage = Loc.GetString("chat-manager-send-dead-chat-wrap-message",
                ("deadChannelName", Loc.GetString("chat-manager-dead-channel-name")),
                ("playerName", (playerName)),
                ("message", FormattedMessage.EscapeText(message)));
            _adminLogger.Add(LogType.Chat, LogImpact.Low, $"Dead chat from {source}: {message}");
        }

        _chatManager.ChatMessageToMany(ChatChannel.Dead, message, wrappedMessage, source, hideChat, true, clients.ToList(), author: player.UserId);
    }
}
