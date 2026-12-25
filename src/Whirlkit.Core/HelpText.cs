namespace Whirlkit.Core;

public sealed record HelpOption(string Label, string Use);

/// <param name="Does">What it does, in one sentence.</param>
/// <param name="When">When someone would want it.</param>
public sealed record HelpTopic(WheelIcon Icon, string Label, string Does, string When, IReadOnlyList<HelpOption> Options);

/// <summary>
/// Explains everything on the wheel, in plain words. A test checks that nothing on the wheel is missing here.
/// </summary>
public static class HelpText
{
    public static IReadOnlyList<HelpTopic> Topics { get; } =
    [
        new(WheelIcon.Compress, "Compress",
            "Makes a photo's file smaller. It stays just as wide and high.",
            "Use it when a photo is too big to send, upload or store.",
            [
                new("Best", "Looks the same as before."),
                new("Balanced", "Smaller again. Good for WhatsApp and mail."),
                new("Smallest", "The smallest file. Some fine detail goes."),
                new("Size limit…", "You type a size, such as 100 KB. For forms that only take small photos."),
            ]),
        new(WheelIcon.Reduce, "Reduce",
            "Gives a photo fewer pixels, so it is less wide and high.",
            "Use it when a photo is larger than a website or message needs. It never makes a photo bigger.",
            [
                new("Half", "Half as wide and half as high."),
                new("1920 px", "Fills a Full HD screen."),
                new("1280 px", "For websites and chat."),
                new("800 px", "For mail."),
            ]),
        new(WheelIcon.Convert, "Convert",
            "Saves a photo as another kind of file.",
            "Use it when a website or program does not accept the file you have.",
            [
                new("JPG", "Opens everywhere. Best for photos."),
                new("PNG", "Keeps every detail and see-through parts. Best for logos and screenshots."),
                new("WebP", "Smaller than JPG. Made for websites."),
                new("PDF", "Puts all selected photos in one PDF, one per page."),
                new("GIF", "For older programs that ask for it. Only 256 colours."),
                new("ICO", "An icon for a Windows program or folder."),
            ]),
        new(WheelIcon.Convert, "Convert, for video and sound",
            "Select videos or songs, and Convert shows other choices.",
            "Use it when a phone, TV or website does not play the file you have. It works without internet.",
            [
                new("MP4", "A video that plays everywhere."),
                new("WebM", "A video made for websites. Takes longer."),
                new("GIF", "A moving picture of the first 15 seconds, without sound."),
                new("MP3", "Only the sound. Plays everywhere."),
                new("M4A", "Sound that phones like. A little smaller than MP3."),
                new("WAV", "Sound without any loss. Big files."),
                new("FLAC", "Sound without any loss, but smaller than WAV. For songs."),
                new("OGG", "Sound for games and websites. For songs."),
            ]),
        new(WheelIcon.Edit, "Edit",
            "Opens one photo to crop it, turn it, or draw arrows, boxes and words on it.",
            "Use it to cut away what should not be seen, make a passport photo, or show someone where to look.",
            []),
        new(WheelIcon.Organize, "Organize",
            "Sorts files into folders, or gives them new names.",
            "Use it to tidy a full folder such as Downloads.",
            [
                new("By type", "Into Images, Videos, Documents and so on."),
                new("By month", "Into one folder per month, such as 2026-12."),
                new("By date", "Into one folder per day. Photos go by the day they were taken."),
                new("Rename…", "New names for many files at once, with numbers or dates."),
            ]),
        new(WheelIcon.Pack, "ZIP · PDF",
            "Puts many files into one, or takes one apart.",
            "Use it to send many files together, or to combine scanned pages.",
            [
                new("Make ZIP", "One ZIP out of everything you selected."),
                new("Open ZIP", "Unpacks a ZIP into a new folder."),
                new("Join PDFs", "Several PDFs into one, in the order of their names."),
                new("Split PDF", "Every page becomes its own PDF."),
            ]),
        new(WheelIcon.Clipboard, "Clipboard",
            "Shows what you copied before: text, pictures and files. Click one and it is pasted where you were.",
            "Use it when you copied something new but need the one from before.",
            []),
        new(WheelIcon.Tools, "Tools",
            "Extras that work without selecting files.",
            "Use them to copy text that cannot be selected, or to save a video.",
            [
                new("Screen text", "Drag over any words on the screen, even in a picture, and they are copied."),
                new("Photo text", "Copies the words in the photo you selected, such as a bill."),
                new("Video", "Saves a video from a link, or only its sound."),
                new("Settings", "Colours, wheel size, shortcut and more."),
                new("Help", "This page."),
            ]),
    ];
}
