![Weapon Build Bridge](docs/banner.webp)

# Weapon Build Bridge

[English](#english)

SPT 무기 프리셋을 게임과 웹 사이에서 주고받는 클라이언트 모드입니다.

웹 빌더 [Weapon Build Workbench](https://weaponbuildworkbench.pages.dev)에서 만든 프리셋을 짧은 코드로 복사해 게임에서 열거나, 반대로 게임에서 보고 있는 무기 구성을 코드로 복사해 웹으로 가져갈 수 있습니다.

![빌드 편집 화면 왼쪽의 WEAPON BUILD BRIDGE 패널](docs/screenshot.png)

## 중요한 점

불러온 프리셋은 **저장 안 된 상태로만** 표시됩니다.

- 프리셋 목록에 바로 들어가지 않습니다.
- 프로필에 아무 영향이 없습니다.
- 게임에서 직접 저장할 때만 프리셋이 되고 프로필에 기록됩니다.
- 저장하지 않고 닫으면 아무것도 남지 않습니다.

## 요구 사항

SPT 5.0 이상이 필요합니다.

## 설치

1. 모드 파일을 받습니다.
2. SPT 게임 폴더에 압축을 풉니다. `BepInEx/plugins/WeaponBuildBridge/WeaponBuildBridge.dll`이 들어가면 됩니다.
3. 게임을 실행합니다. 설치 후 바로 쓸 수 있습니다.

## 사용법

게임에서 무기 프리셋 빌드 편집 화면을 열면 왼쪽에 **WEAPON BUILD BRIDGE** 패널이 보입니다.

### 웹에서 만든 프리셋 열기 (Import code)

1. 웹 빌더에서 짧은 코드(`WBB1.…`)를 복사합니다. 전체 JSON도 됩니다.
2. 게임 빌드 편집 화면에서 **Import code**를 누릅니다.
3. 구성이 표시됩니다. 마음에 들면 게임에서 저장하고, 아니면 그냥 닫으면 됩니다.

### 게임 구성을 웹으로 가져가기 (Export code)

빌드 편집 화면이나 모딩 화면에서 **Export code**를 누르면 현재 구성이 짧은 코드로 클립보드에 복사됩니다. 웹 빌더 가져오기에 붙여넣으면 됩니다.

### 여러 프리셋 한꺼번에

- **Export all**: 저장된 커스텀 프리셋 전체(기본 프리셋 제외)를 복사합니다. 형식은 아래 F12 **Export format** 설정을 따릅니다. 짧은 코드면 한 줄에 하나씩, 전체 JSON이면 JSON 배열로 복사됩니다.
- **Import all**: 코드 여러 줄이나 JSON 배열, 이어 붙인 전체 JSON을 복사한 뒤 누르면, 누를 때마다 다음 프리셋이 저장 안 된 상태로 열립니다. 원하는 것만 저장하세요.

### 설정 (F12)

- **Export format**: 내보내기 형식을 짧은 코드(`WBB1.…`)와 전체 JSON 중에서 고를 수 있습니다.
- **Export all presets to file**: 커스텀 프리셋 전체를 JSON 파일로 저장합니다. 파일은 `BepInEx/config/WeaponBuildBridge/` 폴더에 날짜·시간이 붙은 이름으로 만들어집니다.
- **Debug logging**: 문제 제보용 로그를 자세히 남깁니다. 평소에는 꺼 두세요.

## 주의사항

- 프리셋 이름은 영문·숫자·공백·하이픈·밑줄만, 최대 30자까지 쓸 수 있습니다. 게임 자체 규칙입니다.
- 모드로 추가한 무기·부품은 웹에 없어서 웹 빌더에서 고를 수 없고, 그런 부품이 든 프리셋을 웹에서 열면 이름과 아이콘 없이 표시됩니다. 게임 안에서는 설치된 데이터 그대로 열립니다.

## 웹 빌더

https://weaponbuildworkbench.pages.dev

게임을 켜지 않고 무기를 조립해 보고, 스탯을 확인하고, 다른 사람이 올린 프리셋을 구경할 수 있습니다.

![웹 빌더 도식 보기에서 조립한 무기 구성과 완성 무기 정보](docs/screenshot-web.png)

![웹 빌더 목록 보기에서 슬롯별 부품 구성](docs/screenshot-web-list.png)

![공유 게시판에서 프리셋 상세 보기](docs/screenshot-board.png)

## 제작

AI의 도움을 받아 작성되었고, 개발자의 검수 및 테스트를 완료했습니다.

## 문제 제보

문제가 있으면 [GitHub 이슈](https://github.com/DWUWD/WeaponBuildBridge/issues)로 제보해 주세요.

## 빌드 방법

.NET 10 SDK가 필요합니다. 저장소 루트에서 실행하세요.

```bash
dotnet build WeaponBuildBridge -c Release
```

의존 패키지는 `nuget.config`에 적힌 SP-Tushonka NuGet 피드에서 자동으로 받아오므로, SPT 설치본은 필요하지 않습니다.

산출물은 `dist/BepInEx/plugins/WeaponBuildBridge/WeaponBuildBridge.dll`입니다. `dist` 폴더 내용을 SPT 게임 폴더에 복사하면 설치됩니다.

## 라이선스

MIT License. [LICENSE](LICENSE)를 참고하세요.

---

# English

A client mod that moves SPT weapon presets between the game and the web.

Copy a preset made in the web builder [Weapon Build Workbench](https://weaponbuildworkbench.pages.dev) as a short code and open it in game, or copy the weapon build you are looking at in game and take it to the web.

![The WEAPON BUILD BRIDGE panel on the left of the build editor](docs/screenshot.png)

## The important part

An imported preset is shown **unsaved**.

- It does not go into your preset list right away.
- It does not touch your profile.
- It becomes a preset and is written to your profile only when you save it yourself in game.
- Close it without saving and nothing remains.

## Requirements

SPT 5.0 or later.

## Install

1. Download the mod file.
2. Extract it into your SPT game folder so that `BepInEx/plugins/WeaponBuildBridge/WeaponBuildBridge.dll` is in place.
3. Start the game. It is ready to use right after installing.

## How to use

Open the weapon preset build editor in game and you will see a **WEAPON BUILD BRIDGE** panel on the left.

### Open a preset made on the web (Import code)

1. Copy the short code (`WBB1.…`) from the web builder. Full JSON also works.
2. Press **Import code** in the build editor.
3. The build is shown. Save it in game if you like it, or just close it.

### Take a game build to the web (Export code)

Press **Export code** in the build editor or the modding screen. The current build is copied to the clipboard as a short code. Paste it into the web builder's import.

### Many presets at once

- **Export all**: copies all your custom presets (default presets excluded). The format follows the F12 **Export format** setting below: one short code per line, or a JSON array when full JSON is selected.
- **Import all**: copy several lines of codes, a JSON array, or several full JSON presets back to back, then press it. Each press opens the next preset unsaved. Save only the ones you want.

### Settings (F12)

- **Export format**: choose between the short code (`WBB1.…`) and full JSON.
- **Export all presets to file**: saves all custom presets as a JSON file in `BepInEx/config/WeaponBuildBridge/`, with the date and time in the file name.
- **Debug logging**: writes detailed diagnostic detail to the log for issue reports. Leave it off for normal use.

## Notes

- Preset names can use letters, digits, spaces, hyphens and underscores only, up to 30 characters. That is the game's own rule.
- Weapons and parts added by mods are not in the web data, so they cannot be picked in the web builder, and a preset containing them shows them without names or icons on the web. In game they open normally, using your installed data.

## Web builder

https://weaponbuildworkbench.pages.dev

Build weapons, check stats, and browse presets other people shared, without starting the game.

![A build in the web builder diagram view, with finished-weapon stats](docs/screenshot-web-en.png)

![The same build in the web builder list view, part by slot](docs/screenshot-web-en-list.png)

![A preset detail view on the shared board](docs/screenshot-board-en.png)

## About

Created with the help of AI, and reviewed and tested by the developer.

## Report an issue

If you run into a problem, please report it as a [GitHub issue](https://github.com/DWUWD/WeaponBuildBridge/issues).

## Building

You need the .NET 10 SDK. Run this from the repository root:

```bash
dotnet build WeaponBuildBridge -c Release
```

Dependencies are restored automatically from the SP-Tushonka NuGet feed listed in `nuget.config`, so no SPT install is required.

The output is `dist/BepInEx/plugins/WeaponBuildBridge/WeaponBuildBridge.dll`. Copy the contents of `dist` into your SPT game folder to install it.

## License

MIT License. See [LICENSE](LICENSE).
