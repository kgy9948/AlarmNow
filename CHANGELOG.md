# Changelog

## 1.7.1 (2026-12-25) — 창 크기와 업데이트 고침 · Window size and update fixes
- 창이 최대화 · 최소화에서 돌아올 때마다 길어져 알람 목록 아래쪽이 화면 밖으로 나가던 문제를 고쳤습니다 (PC)
- 앱 안에서 업데이트하면 지금 쓰는 WakeMesh 가 그 자리에서 바뀝니다. 모든 사용자용으로 폴더를 직접 골라 설치했을 때 사용자 폴더에 하나 더 깔리고 쓰던 것은 옛 버전으로 남던 문제를 고쳤습니다 (PC)
- **Android 1.7.1**: 앱을 켜면 Google 의 'Android 개발자 확인' 제도를 알려 주는 안내가 나옵니다. 이번만 닫기 · 다음 업데이트까지 닫기 · 평생 보지 않기 중에서 고르고, 설정에서 다시 볼 수 있습니다

---
- The window no longer gets taller each time it returns from maximised or minimised, which pushed the end of the alarm list off the screen (PC)
- Updating from inside the app now replaces the WakeMesh you use. If it was installed for all users in a folder of your choice, a second copy went into your user folder and the one in use stayed old (PC)
- **Android 1.7.1**: A notice about Google's Android developer verification appears when the app opens. Close it once, until the next update or for good; Settings can bring it back

## 1.7.0 (2026-12-25) — 새 이름 WakeMesh · New name: WakeMesh
- **AlarmNow 의 이름이 WakeMesh 로 바뀌었습니다.** 설정과 기록은 그대로 이어집니다. 옛 명령 `alarmnow` 도 계속 쓸 수 있습니다
- 아이콘 · 시작 애니메이션 · 강조 색을 새로 만들었습니다
- **명령줄로 알람 다루기**: `wakemesh status · next · list · in 10 라면 · add 07:30 · remove · stop · skip · unskip · devices`. `--json` 을 붙이면 다른 프로그램이 읽기 좋은 형식으로 나옵니다
- **업데이트한 뒤 다시 켜기** (설정 › 업데이트, PC): 업데이트가 끝나면 쓰던 상태로 다시 켤지 고릅니다
- 연결해 둔 폰과 알람은 그대로입니다. PC 와 폰 중 한쪽만 업데이트해도 함께 울립니다
- 왼쪽 메뉴의 아이콘이 비어 보이던 문제를 고쳤습니다

---
- **AlarmNow is now WakeMesh.** Your settings and history carry over, and the old `alarmnow` command keeps working
- New icon, start animation and accent colour
- **Alarms from the command line**: `wakemesh status · next · list · in 10 Tea · add 07:30 · remove · stop · skip · unskip · devices`. Add `--json` for output other programs can read
- **Reopen after an update** (Settings › Updates, PC): choose whether the app comes back the way it was
- Linked phones and alarms stay as they are, and both ring together even if only one side is updated
- Fixed the empty icons in the menu on the left

## 1.6.0 (2026-12-22) — 부팅 애니메이션 · Startup animation
- **앱을 켤 때 짧은 부팅 애니메이션**: 시곗바늘이 돌아 제자리에 서고 따르릉 울립니다. 이어서 로고 자리에서 원이 열리며 바로 앱 화면이 나옵니다 (약 1.5초)
- **끄기**: 설정 › 화면 의 부팅 애니메이션 항목. 클릭하거나 키를 누르면 그때만 건너뜁니다. Windows 의 애니메이션 효과를 꺼 두었으면 나오지 않습니다
- **Android 앱**에도 같은 애니메이션과 끄기 스위치 (설정). 화면을 누르면 건너뜁니다

---
- **A short startup animation**: the clock hands spin into place and the alarm rings, then a circle opens from the logo onto the app (about 1.5 s)
- **Turn it off** with the startup animation switch in Settings › Display. Click or press a key to skip it once. It does not play when animation effects are off in Windows
- **The Android app** has the same animation and switch (in Settings). Tap the screen to skip it

## 1.5.0 (2026-12-22) — 앱 안에서 업데이트 · In-app updates
- **AlarmNow 업데이트 창**: 새 버전 확인 → 달라진 점 → 받기 → 설치 → 다시 열기까지 브라우저를 열지 않고 앱 안에서 끝납니다. AlarmNow 에 맞는 안내가 나오고, '끝낼 때 설치' 와 '이 버전 건너뛰기' 를 고를 수 있습니다
- 설치 권한 요청을 취소하면 앱을 끄지 않고 지금 버전을 그대로 씁니다

---
- **AlarmNow update window**: check, read what changed, download, install and reopen without leaving the app or opening a browser. It shows guidance written for AlarmNow, plus "Install on exit" and "Skip this version"
- Cancelling the administrator prompt now leaves the app running on the current version

## 1.4.1 (2026-12-22) — 깜빡임 · 끊김 고침 · Flicker fixes
- **페이지를 바꿀 때 깜빡이던 것 고침**: 예전에는 덜 그려진 화면이 최대 0.1초 동안 조각조각 보였습니다. 이제 다 그린 뒤 한 번에 바뀝니다
- **창이 사라졌다 나타나지 않음**: 테마 · 언어 · 모니터 배율이 바뀔 때 새 창을 다 그린 뒤 바꿔 끼웁니다. 알림 영역에 있거나 최소화한 창은 저절로 튀어나오지 않고, 다른 프로그램(게임)을 쓰는 중이면 포커스를 가져오지 않으며, 최대화한 창은 그대로 최대화됩니다
- 게임 전체 화면 전환처럼 배율이 잠깐 바뀔 때 여러 번 다시 그리지 않음 · 같은 페이지를 다시 그려도 보던 자리 유지
- **알림 영역 아이콘이 없어졌다 생기지 않음**: 탐색기가 다시 시작되거나 화면 배율이 바뀌어도 아이콘을 다시 넣고 (관리자 권한으로 켠 경우 포함), 끝낼 때 남는 유령 아이콘을 지웁니다
- 알림 영역으로 시작할 때 창이 한순간 번쩍이던 것 고침

---
- **No more flicker when switching pages**: half-drawn pages used to show for up to 0.1 s; the new page now appears all at once
- **The window no longer vanishes and comes back** when the theme, language or monitor scale changes. Hidden or minimized windows stay put, focus is not taken from the app or game you are using, and maximized windows stay maximized
- Brief scale changes (a game going full screen) no longer redraw the window several times; refreshing a page keeps your scroll position
- **The notification area icon stays**: it is put back when Explorer restarts or the scale changes (also when running as administrator), and no ghost icon is left after exit
- No window flash when starting in the notification area

## 1.4.0 (2026-12-18) — 처음 설정 · First-run setup
- **처음 설정 마법사 (PC)**: 처음 설치하고 켜면 6단계 안내가 뜹니다 — ① 모양(테마 자동 · 심플 라이트 · 심플 다크, 언어 자동 · 한국어 · English) ② 시작(Windows 로그인 때 알림 영역에서 시작, 업데이트 자동 확인 · 설치) ③ 알람(다시 알림 · 최대 울림 · 소리 · 음량 · 점점 크게 · 이 PC 에서 울리기) ④ 폰 · 기기 연결(기본 울릴 곳, 마치면 바로 연결 QR) ⑤ 실험실(기본 꺼짐, 시스템을 바꾸는 것은 원래의 경고 창을 그대로 거침) ⑥ 요약. '다음'을 눌러야 저장되고 '건너뛰기'는 그 단계를 바꾸지 않으며, 아무것도 고르지 않으면 지금 값 그대로입니다. 키보드: Enter 다음 · Alt+← 이전 · Esc 닫기.
- **처음 설정 마법사 (폰)**: ① 모양(테마 · 앱 언어) ② 권한 — 알림 · 정확한 알람 · 잠금 화면 위 전체 화면 · 배터리 최적화 제외를 왜 필요한지와 함께 보여 주고 바로 허용 화면으로 ③ 알람(진동 · 소리 · 점점 크게 · 다시 알림) ④ PC 연결(QR · 코드 붙여넣기, 연결돼 있으면 함께 울리기 설정) ⑤ 실험실 ⑥ 요약. 처음 설치 때는 알림 권한을 마법사에서 설명과 함께 묻습니다.
- 둘 다 설정 › **'처음 설정 다시'** 로 언제든 다시 열 수 있고, 이전 버전에서 업데이트한 경우에는 뜨지 않습니다 (한 번 열면 중간에 닫아도 다시 뜨지 않음).
- 폰: Android 13 이상에서 이 앱만 다른 언어(한국어 · English)를 고를 수 있습니다.
- 폰 앱도 1.4.0

---
- **First-run setup (PC)**: a fresh install opens a 6-step guide — ① Look (theme Auto / Simple light / Simple dark, language Auto / 한국어 / English) ② Startup (start in the notification area at Windows sign-in, automatic update check / install) ③ Alarms (snooze, max ring time, sound, volume, fade-in, ring on this PC) ④ Phone and devices (default ring target, show the pairing QR right after) ⑤ Labs (off by default; ones that change the system go through their usual warning) ⑥ Summary. Choices are saved with 'Next', 'Skip' leaves a step unchanged, and choosing nothing keeps the current values. Keyboard: Enter next, Alt+← back, Esc close.
- **First-run setup (phone)**: ① Look (theme, app language) ② Permissions — notifications, exact alarms, full screen over the lock screen and battery-optimisation exemption, each with why it's needed and a button to the right system screen ③ Alarms (vibration, sound, fade-in, snooze) ④ PC connection (QR or paste code; ring-together options when connected) ⑤ Labs ⑥ Summary. On a fresh install the notification permission is asked in the guide, with an explanation.
- Both can be reopened any time from Settings › **'Run setup again'**; it doesn't appear after updating from an earlier version (once opened, it won't come back even if closed midway).
- Phone: on Android 13+ you can pick a language just for this app (Korean / English).
- Phone app is 1.4.0 too

## 1.3.1 (2026-12-18) — 업데이트 확인 · Update check
- 업데이트 확인이 사이트의 releases.json 을 먼저 읽어 GitHub 요청 한도(403)에 덜 걸립니다 (3시간 이내 정보는 그대로 쓰고, 아니면 GitHub 에 물어봄).
---
- Update checks read the site's releases.json first, so they hit GitHub's rate limit (403) less often (data under 3 hours old is used as is, otherwise GitHub is asked).

## 1.3.0 — 2026-12-18
- **🧪 실험실 2차** (모두 기본 꺼짐). 시스템 설정을 바꾸는 기능은 켤 때 무엇을 바꾸는지 · 생길 수 있는 문제 · 되돌리는 법을 보여 주는 경고를 띄우고 '이해했고 켭니다'를 눌러야 켜집니다. 바꾸기 전 값을 저장해 두었다가 끄면 정확히 되돌립니다.
- ⚠ PC — **전원 계획에서 절전 모드 해제 타이머 허용**: 지금 전원 계획의 '절전 모드 해제 타이머 허용'(SUB_SLEEP / RTCWAKE)을 전원 연결 · 배터리 모두 '사용'으로 바꿔 '절전에서 깨워 울리기'가 실제로 PC 를 깨우게 합니다 (관리자 권한이 필요하면 그때만 물음).
- ⚠ PC — **울릴 때 음소거 해제 · 음량 50 % 보장**: PC 에서 울리는 동안만 Windows 음소거를 풀고 음량을 50 % 로 올렸다가, 끝나면 원래대로 (앱이 갑자기 꺼져도 다음 시작 때 되돌림).
- PC — **알람 5분 전부터 절전 막기**: 다음 알람 직전에 PC 가 저절로 잠들어 알람을 놓치지 않게 (시스템 설정은 바꾸지 않음).
- ⚠ 폰 — **알람 음량 최소 60 % 보장**: 알람 음량이 너무 작으면 울리는 동안만 60 % 로 올렸다가 되돌림.
- ⚠ 폰 — **방해 금지 모드여도 울리기**: 방해 금지가 알람을 막고 있으면 울리는 동안만 '알람만 허용'으로 바꿨다가 되돌림 (방해 금지 권한 필요 · Android 14 까지, 15 이상은 앱이 바꿀 수 없어 안내만).
- 폰 — **일어났는지 확인**: 알람을 끄고 3분 뒤 '일어났나요?'를 묻고, 90초 안에 누르지 않으면 다시 울림.
- **실험실 › 모두 되돌리기** (PC · 폰): 실험실이 바꾼 시스템 값을 모두 원래대로 되돌리고 실험 기능을 모두 끕니다. PC 는 명령 줄 `alarmnow labs` (상태) · `alarmnow labs revert`, 앱을 제거할 때도 되돌립니다.
- 폰 앱도 1.3.0

---
- **🧪 Labs, round 2** (all off by default). Features that change system settings show a warning first — what changes, possible problems and how to undo — and only turn on after 'I understand, turn it on'. The original values are saved and restored exactly when turned off.
- ⚠ PC — **Allow wake timers in the power plan**: sets 'Allow wake timers' (SUB_SLEEP / RTCWAKE) in the current power plan to Enable for both plugged in and on battery, so 'Wake from sleep to ring' can actually wake the PC (asks for admin rights only if needed).
- ⚠ PC — **Unmute and ensure 50 % volume while ringing**: unmutes Windows and raises it to 50 % only while an alarm rings on the PC, then puts it back (also after an unexpected exit, at the next start).
- PC — **Stay awake 5 minutes before an alarm**: keeps the PC from falling asleep on its own right before the next alarm (no system settings changed).
- ⚠ Phone — **Keep alarm volume at least 60 %**: if the alarm volume is too low, raises it to 60 % only while ringing, then restores it.
- ⚠ Phone — **Ring through Do Not Disturb**: if Do Not Disturb is blocking alarms, switches it to 'Alarms only' while ringing, then back (needs Do Not Disturb access; Android 14 and earlier — on 15+ apps can't change it, so it only explains).
- Phone — **Wake-up check**: 3 minutes after you dismiss, asks "Are you up?"; if you don't tap within 90 seconds, it rings again.
- **Labs › Revert all** (PC and phone): puts back every system value Labs changed and turns all experiments off. On the PC also `alarmnow labs` (status) / `alarmnow labs revert`, and uninstalling restores them too.
- Phone app is 1.3.0 too

## 1.2.0 — 2026-12-18
- **폰에서도 알람 추가**: 폰 앱의 '이 폰 알람'에서 시각 · 반복 요일 · 이름 · 소리 · 진동 · 켜기/끄기를 정하고 고치거나 지울 수 있습니다. 폰이 직접 정확한 시각을 지키고(절전 중에도), 울리면 PC 와 연결된 다른 기기도 같이 울립니다. 어디서 꺼도 전부 멈추고, 다시 알림은 폰이 맡습니다. 알람마다 'PC · 다른 기기도 같이 울리기'를 끌 수 있습니다.
- **빠른 알람(타이머)**: 5분 · 10분 · 15분 · 30분 · 1시간 뒤 또는 직접 정한 분 뒤에 한 번 울리고, 울리면 목록에서 사라집니다. 알림 영역 메뉴와 CLI(`alarmnow in 10`)에서도. 다시 알림도 초 단위로 정확해졌습니다.
- **다음 한 번 건너뛰기**: 반복 알람의 다음 회차만 건너뜁니다 (휴일 등). 알람 목록 · 알림 영역 메뉴('다음 알람 건너뛰기') · CLI(`alarmnow skip` / `unskip`).
- **PC 소리 강화**: 내 소리 파일(MP3 · WAV · WMA 등), 이 앱만의 음량, 점점 커지는 소리(15초 ~ 2분).
- **폰 소리 강화**: 알람 소리 고르기, 점점 커지는 소리, 이 폰 알람의 다시 알림 시간.
- **폰에 PC 다음 알람 표시**: PC 가 '이 폰에서 울릴 다음 알람'을 폰에 알려 주어 폰 앱에 보입니다.
- **🧪 실험실** (모두 기본 꺼짐): PC — 절전에서 깨워 울리기, 끄려면 계산 문제 풀기, 알람 이름 읽어 주기, 10분 전 미리 알림(눌러서 건너뛰기). 폰 — 흔들어서 다시 알림, 손전등 깜빡이기, 알람 화면 밝기 최대.
- 폰 앱도 1.2.0

---
- **Add alarms on the phone**: the phone app's 'Alarms on this phone' sets time, repeat days, name, sound, vibration and on/off, and edits or deletes them. The phone keeps exact time itself (even in Doze); when one rings, the PC and other connected devices ring too. Dismiss anywhere stops them all; the phone handles snooze. Each alarm can opt out of ringing other devices.
- **Quick alarm (timer)**: rings once in 5/10/15/30/60 minutes or a custom number of minutes, then leaves the list. Also in the tray menu and CLI (`alarmnow in 10`). Snooze is now exact to the second.
- **Skip next**: skip only the next ring of a repeating alarm (holidays etc.). From the list, the tray menu ('Skip next alarm') and CLI (`alarmnow skip` / `unskip`).
- **Better PC sound**: your own sound file (MP3, WAV, WMA…), an app-only volume, and fade-in (15 s – 2 min).
- **Better phone sound**: pick the alarm sound, fade-in, and the snooze length for phone alarms.
- **Next PC alarm on the phone**: the PC tells each phone its next alarm that will ring there, shown in the phone app.
- **🧪 Labs** (all off by default): PC — wake from sleep to ring, solve a math problem to dismiss, read the alarm name aloud, 10-minute heads-up (click to skip). Phone — shake to snooze, blink the flashlight, full brightness on the alarm screen.
- Phone app is 1.2.0 too

## 1.1.3 — 2026-12-18
- 고침: 다른 프로세스(명령 줄 · 관리자로 다시 실행 등)가 바꾼 설정을 켜져 있는 앱이 몰랐고, 나중에 저장하면서 그 값을 덮어쓰던 문제 (설정 파일이 바뀌면 다시 읽고, 저장 직전에도 다시 읽음)

## 1.1.2 — 2026-12-16
- 고침: 창을 열거나 페이지를 바꿀 때 잠깐 검은 화면 · 반쯤 그린 회색 칸으로 깨져 보이던 문제 (다 그린 뒤 한 번에 보이도록)

## 1.1.1 — 2026-12-15
- 고침: 새 알람 · 알람 고치기에서 시각을 직접 입력한 뒤 Enter 없이 '추가'를 누르면 입력한 시각이 적용되지 않던 문제 (입력하는 대로 바로 반영)
- 폰 앱도 1.1.1 로 버전을 맞춤 (기능 변화 없음)

## 1.1.0 — 2026-12-15
- **폰 알람도 PC · 다른 기기에서**: 폰 시계 앱의 알람이 울리면 PC 와 연결된 다른 폰 · 워치도 같이 울립니다. 폰 앱의 '이 폰 알람을 다른 기기에도 알리기'를 켜고 알림 접근을 허용하면 됩니다 (알람 알림만 봄). PC · 다른 기기에서 끄면 폰 시계 앱의 끄기(또는 다시 알림) 버튼을 대신 누릅니다.
- **울리지 않을 기기**: PC 의 기기 탭에서 기기마다 '이 기기에서 울리기' · '이 기기 알람이 울리면 다른 곳도 같이 울리기', 이 PC 도 '이 PC 에서 울리기'를 끌 수 있습니다. 폰 앱에도 같은 스위치가 있습니다.
- 폰 앱: '다른 기기 울려 보기' 시험 버튼, 알람 알림에 어느 기기의 알람인지 표시
- 고침: PC 앱이 켜자마자 멈추던 문제 (1.0.0)
- 고침: 기기를 2대 이상 연결하면 PC 에서 기기로 보내는 알람 · 끄기가 시간 초과로 실패하던 문제

## 1.0.0 — 2026-12-11
- 첫 출시: PC 알람(시각 · 요일 반복 · 이름), 알림 영역에서 지키기, 로그인할 때 자동 시작
- 폰 앱(Android 8+): QR 로 연결, 잠금 화면 위 전체 화면 알람 · 알람 음량(무음 모드에서도) · 진동, 끄기 · 다시 알림
- 워치: 폰과 이어진 Wear OS · Galaxy Watch 에도 알람 알림(진동 · 버튼)
- 울릴 곳: 알람마다 이 PC 만 · 한 기기만 · 고른 기기들 · 전부, 어디서든 끄면 전부 멈춤
- 기기마다 다른 키로 암호화 (AES-256 + HMAC-SHA256), 중계 서버(ntfy)는 암호문만 봄 · 계정 없음
- CLI: list · next · add · remove · devices
- 심플 다크 / 라이트(자동), 한국어 / English, 자체 자동 업데이트, 버그 리포트 · 문의 · 후원
