# RetardedRecorder

가벼운 Windows 화면 녹화 · 스크린샷 도구 / A lightweight screen recorder & screenshot tool for Windows.

- Windows 10 1809+ : WinUI 3 UI (Mica / Acrylic)
- Windows 7 SP1 ~ 8.1 : 클래식 WinForms UI (`--classic`으로 강제 가능)
- UI 언어는 시스템 언어를 따릅니다 (한국어 / English)

| 단축키 | 동작 |
|---|---|
| Ctrl+Shift+R | 전체 화면 녹화 / 정지 |
| Ctrl+Shift+3 | 영역 녹화 / 정지 |
| Ctrl+Shift+1 | 영역 캡처 |
| Ctrl+Shift+2 | 전체 화면 캡처 |

저장 위치: `사진\RetardedRecorder`, `동영상\RetardedRecorder`

## 빌드

```powershell
# 1) ffmpeg 받기 (저장소에는 포함되지 않음)
powershell -ExecutionPolicy Bypass -File get-ffmpeg.ps1

# 2) 런처 + 클래식 UI (.NET Framework 4.x, Windows 내장 csc)
.\build.bat

# 3) WinUI 3 UI (.NET 8 SDK 필요, 경로가 짧은 곳에서 실행 권장)
dotnet publish RetardedRecorderUI -c Release -r win-x64 -o ui
```

배포 폴더 구성: `RetardedRecorder.exe`, `ffmpeg.exe`, `FFMPEG_LICENSE.txt`, `ui\`

## 라이선스

- RetardedRecorder 소스 코드: [MIT](LICENSE)
- **FFmpeg는 이 저장소에 포함되지 않습니다.** 앱은 `ffmpeg.exe`를 별도 프로세스로 실행만 하며 링크하지 않습니다.
- Releases의 배포 zip에는 [gyan.dev](https://www.gyan.dev/ffmpeg/builds/)의 FFmpeg Windows 빌드(GPL v3, libx264 포함)가 함께 들어 있으며, 해당 바이너리는 GPL을 따릅니다. 라이선스 전문은 `FFMPEG_LICENSE.txt`, 소스는 <https://ffmpeg.org/download.html> 및 gyan.dev 빌드 페이지에서 받을 수 있습니다. 릴리스마다 포함된 FFmpeg 버전을 릴리스 노트에 적습니다.
- Windows App SDK, .NET 런타임: MIT (Microsoft)
