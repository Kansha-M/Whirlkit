#!/bin/bash
# Uses the finished Mac app the way a person would: selects files in Finder, presses the shortcut and the keys on
# the wheel, and looks at what comes out. Only for GitHub's Macs: it moves the mouse, types, and writes into the
# list of what programs are allowed to do, which a Mac that somebody uses does not let anyone touch.
#
#   tests/mac-live.sh <Whirlkit.dmg> <folder for pictures of the screen>
set -uo pipefail
[ "${GITHUB_ACTIONS:-}" = true ] || { echo "Only for GitHub's Macs"; exit 1; }

shots=$(mkdir -p "$2" && cd "$2" && pwd)
id=io.github.kansha-m.whirlkit
failed=0
step=0

# Nothing here should take long. A question from the Mac that nobody answers must not stop everything.
osascript() { perl -e 'alarm shift; exec @ARGV' 20 /usr/bin/osascript "$@"; }
ok() { echo "ok      $1"; }
bad() { echo "FAILED  $1"; failed=1; }
check() { if eval "$2"; then ok "$1"; else bad "$1"; fi; }
shot() { step=$((step + 1)); echo "        $(date +%H:%M:%S) picture $step $1"; screencapture -x "$shots/$(printf %02d $step)-$1.png"; }
until_true() { for _ in $(seq 1 $(($2 * 4))); do eval "$1" && return 0; sleep 0.25; done; return 1; }
key() { osascript -e "tell application \"System Events\" to key code $1"; }
wheel() { osascript -e 'tell application "System Events" to key code 13 using {control down, option down}'; sleep 1; }
# The number keys on the wheel: 1 2 3 4 5 6 7 8.
number() { local codes=(0 18 19 20 21 23 22 26 28); key "${codes[$1]}"; sleep 0.4; }
select_in_finder() { osascript -e "tell application \"Finder\"
    activate
    reveal (POSIX file \"$1\" as alias)
end tell"; sleep 1; }
# Kinds of mouse events: 5 moves, 1 presses, 2 lets go, 6 drags. Give as many "kind,x,y" as needed.
mouse() { osascript -l JavaScript -e "ObjC.import('CoreGraphics'); for (const [kind, x, y] of [$(printf '[%s],' "$@")]) { \$.CGEventPost(0, \$.CGEventCreateMouseEvent(null, kind, {x: x, y: y}, 0)); delay(0.06); }" > /dev/null; }
click() { mouse "5,$1,$2" "1,$1,$2" "2,$1,$2"; }

echo "--- Installing"
hdiutil attach -nobrowse -quiet "$1"
ls -la /Volumes/Whirlkit
ditto /Volumes/Whirlkit/Whirlkit.app /Applications/Whirlkit.app
hdiutil detach -quiet /Volumes/Whirlkit
du -sh /Applications/Whirlkit.app /Applications/Whirlkit.app/Contents/MacOS/* /Applications/Whirlkit.app/Contents/Resources/tools/*
codesign --verify --deep --strict /Applications/Whirlkit.app && ok "the signature holds after copying" || bad "the signature holds after copying"
/System/Library/Frameworks/CoreServices.framework/Frameworks/LaunchServices.framework/Support/lsregister -f /Applications/Whirlkit.app

allow() { # database, service, what it is for
    sudo sqlite3 "$1" "INSERT OR REPLACE INTO access (service, client, client_type, auth_value, auth_reason, auth_version, indirect_object_identifier_type, indirect_object_identifier, flags)
        VALUES ('$2', '$id', 0, 2, 4, 1, 0, '$3', 0);" || echo "could not allow $2"
}
grant() {
    allow "$HOME/Library/Application Support/com.apple.TCC/TCC.db" kTCCServiceAppleEvents com.apple.finder
    for service in kTCCServiceAccessibility kTCCServicePostEvent kTCCServiceScreenCapture; do allow "/Library/Application Support/com.apple.TCC/TCC.db" $service UNUSED; done
    sudo killall tccd 2> /dev/null; sleep 1
}
# The Mac's questions belong to this helper program.
press_allow() {
    # On a busy Mac the question can take a while to appear.
    until_true "osascript -e 'tell application \"System Events\" to exists button \"Allow\" of window 1 of process \"UserNotificationCenter\"' 2> /dev/null | grep -q true" 20
    osascript -e 'tell application "System Events" to tell process "UserNotificationCenter" to click button "Allow" of window 1' 2>&1
}

shot before

work=$HOME/Desktop/Whirltest
mkdir -p "$work"
tools=/Applications/Whirlkit.app/Contents/Resources/tools
"$tools/ffmpeg" -v error -f lavfi -i "testsrc2=size=1600x1000,noise=alls=30" -frames:v 1 -q:v 1 "$work/photo.jpg"
"$tools/ffmpeg" -v error -f lavfi -i testsrc=size=640x360:rate=30:duration=4 -f lavfi -i sine=frequency=440:duration=4 -c:v libx264 -pix_fmt yuv420p -c:a aac "$work/clip.mp4"
check "yt-dlp runs from inside the app" "$tools/yt-dlp/yt-dlp_macos --version"
check "QuickJS runs from inside the app" "echo 'console.log(6*7)' > /tmp/x.js && [ \"\$($tools/qjs /tmp/x.js)\" = 42 ]"

echo "--- Starting"
open -a /Applications/Whirlkit.app
check "it starts" "until_true 'pgrep -x Whirlkit > /dev/null' 20"
sleep 4
shot started
check "it opens at login from now on" "plutil -lint -s $HOME/Library/LaunchAgents/$id.plist"
mouse 5,700,420
icon=$(osascript -e 'tell application "System Events" to tell process "Whirlkit" to get {position, size} of menu bar item 1 of menu bar 2' 2>&1)
echo "        icon in the menu bar: $icon"
check "its icon is in the menu bar" "[[ '$icon' =~ ^[0-9] ]]"
osascript -e 'tell application "System Events" to tell process "Whirlkit" to click menu bar item 1 of menu bar 2' > /dev/null 2>&1; sleep 1; shot menu; key 53; sleep 0.5

echo "--- The first time, with nothing allowed yet"
footprint -p Whirlkit 2> /dev/null | grep -i "footprint:" | head -1
select_in_finder "$work/photo.jpg"
wheel; sleep 1; shot asks-about-finder
# Someone impatient presses the shortcut again. That must not open an empty wheel over the question.
wheel; shot still-asks
echo "        pressing Allow: $(press_allow)"; sleep 2; shot after-allow
number 6; number 1
check "after pressing Allow the wheel opens and knows the file" "until_true '[ -s \"$work/photo.zip\" ]' 10"
rm -f "$work/photo.zip"
printf 'by hand' | pbcopy; sleep 1.2
wheel; number 7; sleep 1; key 125; sleep 0.3; key 36; sleep 2; shot may-not-paste
check "without permission to paste it is still on the clipboard" "[ '$(pbpaste)' = 'by hand' ]"
pkill -x Whirlkit; until_true '! pgrep -x Whirlkit > /dev/null' 10
grant
open -a /Applications/Whirlkit.app; sleep 4

echo "--- A photo, with the keys"
select_in_finder "$work/photo.jpg"
wheel
shot wheel-photo
number 1; shot wheel-compress
number 1
check "Compress made a smaller photo" "until_true '[ -s \"$work/photo (compressed).jpg\" ]' 15"
sleep 1; shot compressed

echo "--- A video, without internet tools"
select_in_finder "$work/clip.mp4"
wheel; number 3; shot wheel-video; number 4
check "Convert made an MP3" "until_true '[ -s \"$work/clip.mp3\" ]' 30"
sleep 1; shot converted

echo "--- A ZIP, with the mouse"
select_in_finder "$work/photo.jpg"
mouse 5,700,420; wheel
# The wheel is around the mouse. ZIP and PDF is down on the left, and "Make ZIP" below it.
mouse 5,680,440 5,650,470 5,620,500; sleep 0.4; shot mouse-over
click 612 508; sleep 0.5; click 652 642
check "Make ZIP made a ZIP" "until_true '[ -s \"$work/photo.zip\" ]' 15"
sleep 0.6; shot zipped
mouse 5,700,420

echo "--- The clipboard"
printf 'copied first' | pbcopy; sleep 1.2
printf 'copied second' | pbcopy; sleep 1.2
printf 'Before: ' > "$work/note.txt"
open -a TextEdit "$work/note.txt"; sleep 3
key '125 using command down'; sleep 0.3
wheel; number 7; sleep 1; shot clipboard
key 125; sleep 0.3; key 125; sleep 0.3; key 36; sleep 2.5
shot pasted
key '1 using command down'; sleep 1.5
check "picking the older text pasted it into TextEdit (there: '$(cat "$work/note.txt")')" "[ '$(cat "$work/note.txt")' = 'Before: copied first' ]"

echo "--- Words on the screen"
printf '{\\rtf1\\ansi\\fs80 Please read this line}' > "$work/words.rtf"
open -a TextEdit "$work/words.rtf"; sleep 2.5
osascript -e 'tell application "System Events" to tell process "TextEdit" to set {position, size} of window 1 to {{100, 60}, {820, 260}}' > /dev/null; sleep 0.5
pick_words() { mouse 5,105,130 1,105,130 6,300,160 6,500,190 6,700,220 6,900,260 2,900,260; }
wheel; number 8; shot wheel-tools; number 1; sleep 2; pick_words; sleep 2; shot picked
# macOS 15 asks once a month about programs that look at the screen.
echo "        pressing Allow: $(press_allow)"; sleep 1; shot allowed
if ! until_true '[[ "$(pbpaste)" == *"Please read this line"* ]]' 4; then wheel; number 8; number 1; sleep 2; pick_words; fi
check "Screen text copied the words" "until_true '[[ \"\$(pbpaste)\" == *\"Please read this line\"* ]]' 15"
echo "        there: $(pbpaste | head -3)"
shot screen-text

echo "--- A video from a link"
printf 'https://media.w3.org/2010/05/sintel/trailer.mp4' | pbcopy; sleep 1.2
select_in_finder "$work/photo.jpg"
wheel; number 8; number 3; sleep 2; shot video
key 36
check "the video from the link was saved beside the photo" "until_true '[ -s \"$work/trailer.mp4\" ]' 60"
sleep 1; shot video-saved

echo "--- Other ways in"
open -a Whirlkit "$work/photo.jpg"; sleep 2; shot opened-with
key 53; sleep 0.5; key 53; sleep 0.5
answer=$(osascript -l JavaScript -e "ObjC.import('AppKit');
    const board = \$.NSPasteboard.pasteboardWithUniqueName; board.clearContents;
    board.writeObjects(\$([\$.NSURL.fileURLWithPath('$work/clip.mp4')]));
    \$.NSPerformService('Whirlkit', board)" 2>&1)
sleep 2; shot services
check "the right-click menu's service answers ($answer)" "[ '$answer' = true ]"
key 53; sleep 0.5; key 53; sleep 0.5

echo "--- Windows"
# Only once: after each of our windows closes, Finder has to be in front again by itself.
select_in_finder "$work/photo.jpg"
wheel; number 4; sleep 2; shot edit; key 53; sleep 1
wheel; number 8; number 4; sleep 2; shot settings; key 53; sleep 1
wheel; number 8; number 5; sleep 2; shot help; key 53; sleep 1
wheel; number 5; shot still-selected; number 4; sleep 2; shot rename; key 53; sleep 1

echo "--- Afterwards"
footprint -p Whirlkit 2> /dev/null | grep -i "footprint:" | head -1
ps -o rss=,%cpu= -p "$(pgrep -x Whirlkit)" | awk '{printf "        memory %d MB, processor %s%%\n", $1 / 1024, $2}'
log="$HOME/Library/Application Support/Whirlkit/errors.log"
# Many people share the address of GitHub's Macs, so GitHub often tells them to ask less. That is no fault of Whirlkit.
if grep -E '^20[0-9]{2}-' "$log" 2> /dev/null | grep -v 'rate limit exceeded'; then bad "nothing went wrong unseen"; cat "$log"; else ok "nothing went wrong unseen"; fi
if ls "$HOME/Library/Logs/DiagnosticReports" 2> /dev/null | grep -i whirlkit; then bad "it never crashed"; else ok "it never crashed"; fi
pkill -x Whirlkit; check "it closes" "until_true '! pgrep -x Whirlkit > /dev/null' 10"
ls -la "$work"

echo "--- As it comes from the internet"
xattr -r -w com.apple.quarantine "0081;$(printf %x "$(date +%s)");Safari;$(uuidgen)" /Applications/Whirlkit.app
spctl --assess --type execute -vv /Applications/Whirlkit.app 2>&1 | head -3
# This waits for an answer to the Mac's question, so do not wait for it.
open -a /Applications/Whirlkit.app > /dev/null 2>&1 &
sleep 5; shot from-the-internet
kill %1 2> /dev/null
exit $failed
