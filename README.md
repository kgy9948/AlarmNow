# WakeMesh

(옛 이름: AlarmNow · formerly AlarmNow)

어디서 울리든 **연결된 모든 기기가 같이** 울립니다. PC 알람은 폰 · 워치에서, 폰 시계 앱의 알람은 PC 와 다른 기기에서. 어디서든 끄면 전부 멈추고, 울리지 않게 할 기기도 고를 수 있습니다.

🌐 https://kgy9948.github.io/WakeMesh/ · ⬇ [릴리스](https://github.com/kgy9948/WakeMesh/releases/latest)

## 기능
- 처음 설정 마법사 (PC · 폰): 모양 · 시작(폰은 알람에 필요한 권한과 그 이유) · 알람 옵션 · 폰/PC 연결 · 실험실 · 요약. 모든 단계 건너뛰기 가능, 설정 › '처음 설정 다시'로 언제든 다시
- PC 알람: 시각 · 요일 반복(매일 · 평일 · 주말 · 직접) · 이름. 창을 닫아도 알림 영역에서 지키고, 로그인하면 자동으로 시작
- 폰 앱(Android 8+): 잠금 화면 위 전체 화면 알람, 알람 음량으로 울림(무음 모드에서도), 진동, 끄기 · 다시 알림
- 워치: 폰과 이어진 Wear OS · Galaxy Watch 로 알람 알림이 넘어가 진동하고, 워치에서 끌 수 있음
- 폰 알람도 함께: 폰 시계 앱의 알람이 울리면 PC 와 다른 폰도 같이 울림 (폰 앱의 '이 폰 알람을 다른 기기에도 알리기' + 알림 접근 허용). PC · 다른 기기에서 끄면 폰 시계 앱의 끄기(다시 알림) 버튼을 대신 누름
- 울리지 않을 기기: 기기마다(이 PC 포함) '울리지 않음', 폰에서는 '다른 기기 알람을 이 폰에서도 울리기'를 끌 수 있음
- 폰에서도 알람 추가: 폰 앱의 '이 폰 알람' (시각 · 요일 · 이름 · 소리 · 진동). 울리면 PC 와 다른 기기도 같이 울림
- 빠른 알람(N분 뒤 한 번) · 다음 한 번 건너뛰기 · 내 소리 파일(MP3 등) · 음량 · 점점 커지는 소리
- 🧪 실험실 (기본 꺼짐): 절전에서 깨워 울리기 · 계산 문제로 끄기 · 알람 이름 읽어 주기 · 10분 전 미리 알림 · 알람 5분 전부터 절전 막기 / 폰: 흔들어서 다시 알림 · 손전등 깜빡이기 · 화면 밝기 최대 · 일어났는지 확인
- ⚠ 시스템을 바꾸는 실험 기능 (켤 때 경고 · 원래 값 백업 · 끄면 정확히 되돌림, '실험실 › 모두 되돌리기' · `wakemesh labs revert` · 제거할 때도 되돌림): PC — 전원 계획의 절전 모드 해제 타이머 허용, 울리는 동안 음소거 해제 · 음량 50 % 보장 / 폰 — 울리는 동안 알람 음량 60 % 보장, 방해 금지 잠깐 풀기 (Android 14 까지)
- 울릴 곳: 이 PC 만 · 한 기기만 · 고른 기기들 · 전부 (알람마다 또는 기본값)
- 어디서든 끄거나 다시 알림을 누르면 나머지 기기도 바로 멈춤
- QR 로 연결: 기기마다 다른 비밀 키, 메시지는 AES-256 + HMAC-SHA256 으로 암호화되어 중계 서버(기본 ntfy.sh)는 내용을 볼 수 없음 · 계정 없음
- CLI · 심플 다크/라이트(자동) · 한국어/English · 자체 자동 업데이트
- 설정 › 정보: 버그 리포트(개인정보를 가린 로그 ZIP + 요약 메일) · 이메일 · X · 후원

## CLI
```
wakemesh add 07:00 출근 준비 --days 12345   # 1=월 … 7=일, 없으면 한 번
wakemesh in 10 라면                         # 10분 뒤 한 번 (빠른 알람)
wakemesh skip [id]                          # 다음 한 번 건너뛰기 (unskip 으로 되돌림)
wakemesh list
wakemesh next
wakemesh remove <id>
wakemesh devices
```

## 앱 성격
| 항목 | WakeMesh |
|---|---|
| 관리자 권한 | X |
| 자동 실행 | O (선택 · 로그인하면 알림 영역에서) |
| NowDock 실행 · 관리 · 업데이트 | O |
| 자체 자동 업데이트 | O |
| 추가 테마 · 클로드 테마 | X |
| CLI | O |

## 알아 둘 것
- PC 가 꺼져 있거나 절전 중이면 PC 알람은 울리지 않습니다 (절전에서 깨어나면 10분 안에 지난 알람은 늦게라도 울림).
- 폰 앱은 중계 서버와 연결 하나를 유지합니다 (배터리 최적화에서 빼 두면 안정적).

## 빌드
- PC: `dotnet build WakeMesh.csproj -c Release` (.NET Framework 4.8)
- Android: `cd android && gradlew assembleRelease` (배포 키는 `android/signing/` — 저장소에 넣지 않음)

## English
WakeMesh rings alarms set on your PC on your phone, its paired watch and other devices at the same moment — and when your phone's clock app rings, the PC and other devices ring too. Pick one device, a few, or all; any device can stay quiet. Dismiss or snooze anywhere and everything stops. Each device pairs by QR code with its own key; messages are encrypted (AES-256 + HMAC-SHA256) so the relay (ntfy) only sees ciphertext. A first-run setup guide (PC and phone; on the phone it explains and asks for the permissions alarms need) can be reopened any time from Settings › 'Run setup again'. MIT License.
