# Claude 사용량 위젯

Windows 화면에 항상 떠 있는 작은 Claude 구독 사용량 위젯입니다. 5시간 한도와 주간 한도의 사용률, 초기화까지 남은 시간을 보여줍니다.

> Anthropic이 만들거나 보증하는 공식 도구가 아닌 개인 프로젝트입니다. Claude는 Anthropic의 상표입니다.

![위젯 화면](docs/screenshot.png)

- **드래그**: 이동(위치 저장) · **더블클릭**: 새로고침 · **우클릭**: 메뉴 · **마우스 올리기**: 상세 정보
- 막대 색: 사용률 70% 미만 초록, 70% 이상 노랑, 90% 이상 빨강
- 값이 흐리게 보이면 최근 조회가 실패해 이전 값을 표시하는 상태입니다.

## 다운로드

[최신 릴리스에서 `ClaudeUsage.exe` 받기](https://github.com/crazyj7/claudeusage/releases/latest/download/ClaudeUsage.exe) · [전체 릴리스 목록](https://github.com/crazyj7/claudeusage/releases)

내려받은 exe를 원하는 폴더에 두고 실행하면 됩니다. 아래 '필요한 것'을 먼저 설치하세요.

## 필요한 것

로그인된 Claude Code CLI, .NET 9 Desktop Runtime

## 동작 방식

기본 5분마다 `claude -p "/usage"`를 실행해 결과를 읽습니다. 모델을 호출하지 않아 토큰을 쓰지 않으며, 위젯이 OAuth 토큰을 직접 다루지 않습니다.
출력 문구를 해석하므로 CLI 업데이트로 문구가 바뀌면 `src/Usage.cs`의 정규식을 고쳐야 할 수 있습니다.

설정은 exe 옆 `settings.json`에 저장됩니다. CLI를 찾지 못하면 `ClaudePath`에 `claude.exe`의 전체 경로를 넣으세요.

## 빌드와 테스트

```powershell
dotnet publish src -c Release -r win-x64 --self-contained false -p:PublishSingleFile=true -o dist
dotnet run --project tests -- --live
```

## 라이선스

[MIT](LICENSE)
