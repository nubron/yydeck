# 덱(단축키 버튼 영역) 시안 명세

시안: `deck-a.html/png`(아이콘형), `deck-b.html/png`(색 구분형), `deck-c.html/png`(미니멀 키캡형). PNG마다 다크(A 그래파이트)와 라이트(B 페이퍼 키캡)를 나란히 놓았고, 실제 크기의 1.5배로 그렸다.
치수는 96 DPI(배율 100%) 기준 px다. 색 토큰은 `../design-spec.md`의 것을 그대로 쓰고, 새 토큰만 아래에 적는다.

공통(세 안 모두 같음)
- 버튼 80×80, 모서리 6, 4열, 간격 6, 바깥 여백 8 (창 너비 354 그대로).
- 테두리: 1px border. 아래 테두리(edge)는 라이트가 2px #CFCAC2, 다크는 A·B에서 1px border 색, C에서만 2px #161616.
- 호버 = hover 바탕 + hover 테두리. 눌림 = press 바탕, 아래 테두리 1px로 줄이고 내용(아이콘, 글자)을 1px 아래로, 라벨 색 text-2.
- 묶음(폴더 묶음): 오른쪽 아래 강조색 삼각형 5×8 (right 7, bottom 6), 지금과 같다.
- 뒤로: 바탕 없음, border-strong 점선, 글자 text-2. 호버 때만 hover 바탕.
- [+]: 바탕 없음, border 점선, 가운데 + (Segoe Fluent Icons E710, 22px, text-2).
- 없는 파일(대상 경로가 없음): 라벨 text-2, 오른쪽 위(right 6, top 6)에 지름 14 danger 원 + 흰/바탕색 "!" (Segoe UI Bold 10px).
- 라벨 줄바꿈: 띄어쓰기와 `\n` 기준, 최대 2줄, 넘치면 마지막 줄 끝 말줄임(…). 띄어쓰기 없는 한 단어가 한 줄에 안 들어가면(예: "주간보고.xlsx") B·C는 글자를 13px→12px로 한 단계 줄이고, 그래도 넘치면 말줄임. A는 원래 12px이라 그대로 들어간다.

---

## A. 아이콘형 (추천)

배치(버튼 안 좌표)
- 아이콘: 32×32 칸, 가로 가운데, top 10 (시안은 30px로 그려 top 11). Windows 아이콘은 32px 원본 크기 그대로 그려 흐려지지 않게 한다.
- 라벨: left 4, right 4, top 45, 맑은 고딕 12px(9pt) Regular, 줄 간격 15, 가운데 정렬, 최대 2줄(45~75).
- 종류 글자: **없앤다.** 이유: (1) 아이콘이 종류를 더 빨리 알려 준다(엑셀 아이콘 = 엑셀 파일). (2) 80px 칸에 종류 글자 + 아이콘 + 두 줄 라벨을 다 넣으면 빽빽하고 라벨이 12px 아래로 작아져야 한다. (3) 종류는 편집 창과 툴팁에서 볼 수 있다. 툴팁에 "웹사이트 · https://..."처럼 종류와 대상을 같이 보여 주기를 권한다(선택).

아이콘 목록

| 종류 | 아이콘 | 출처 |
|---|---|---|
| 프로그램 (notepad.exe, calc.exe 등) | 그 프로그램 아이콘 | Windows (SHGetFileInfo) |
| 파일 (엑셀/워드/PPT/PDF/한글/그 밖) | 연결된 프로그램의 문서 아이콘 | Windows (SHGetFileInfo) |
| 폴더 | 폴더 아이콘(다운로드처럼 특수 폴더는 그 아이콘) | Windows (SHGetFileInfo) |
| 웹사이트 | 지구본 | Segoe Fluent Icons `E774` (Globe) |
| 단축키 | 키보드 | `E765` (KeyboardClassic) |
| 텍스트 | 말풍선 | `E8BD` (Message) |
| 여러 동작 | 겹친 사각형 | `E8C8` (Copy) |
| 묶음 | 네 칸 격자 + 삼각형 | `E8A9` (ViewAll) |
| 뒤로 | 왼쪽 화살표 | `E72B` (Back) |
| [+] | 더하기 | `E710` (Add) |
| 없는 파일 / 알 수 없는 파일 | 빈 문서 (text-3) | `E8A5` (Document) |

글리프 코드는 이 PC(Win11)에서 Segoe Fluent Icons와 Segoe MDL2 Assets 둘 다 같은 모양으로 그려지는 것을 브라우저로 확인했다(E765만 두 글꼴 모양이 조금 다름).

새 토큰: `icon` (글리프 색) 다크 #C8C8C8, 라이트 #5A554E. 눌림·뒤로는 text-2, 없는 파일은 text-3.

GDI+ 구현 메모 (난이도: **보통**, 약 100~150줄)
- 글리프: `new Font("Segoe Fluent Icons", 28f, GraphicsUnit.Pixel)`. 만든 뒤 `font.Name`이 요청한 이름과 다르면(대체 글꼴로 바뀜) "Segoe MDL2 Assets"(Win10)로 다시 만든다. `TextRenderer.DrawText(g, "", font, rect, color, HorizontalCenter|VerticalCenter|NoPadding)`.
- Windows 아이콘: `SHGetFileInfo(path, 0, ref info, size, SHGFI_ICON|SHGFI_LARGEICON)` → `Icon.FromHandle(info.hIcon)`을 `(Icon)Clone()` 또는 Bitmap으로 바꾼 뒤 **`DestroyIcon(info.hIcon)`**(안 하면 GDI 핸들이 샌다). `g.DrawIcon(icon, x, y)`. `Icon.ExtractAssociatedIcon`은 폴더에서 안 되고 경로가 꼭 있어야 하므로 SHGetFileInfo 하나로 통일하는 편이 낫다.
- 대상별 아이콘은 `Dictionary<string, Bitmap>`에 캐시하고, 설정을 다시 불러올 때만 비운다. Paint마다 추출하지 않는다.
- **경로 없는 프로그램(notepad.exe, calc.exe)**: SHGetFileInfo에 "notepad.exe"만 주면 현재 폴더 기준으로 찾아 실패하거나 일반 exe 아이콘이 나온다(미확인: 버전에 따라 다름). 순서대로 찾는다:
  1. `Environment.ExpandEnvironmentVariables(target)` (예: `%USERPROFILE%\Downloads`, `%WINDIR%\...`).
  2. 경로가 rooted이면 그대로 쓴다.
  3. 아니면 `HKLM`/`HKCU\SOFTWARE\Microsoft\Windows\CurrentVersion\App Paths\<이름>`의 기본값(예: excel.exe, chrome.exe가 여기 있다).
  4. 그래도 없으면 `SearchPath`(kernel32) 또는 PATH 폴더(`System32` 포함)를 돌며 `File.Exists`.
  5. 확장자가 없으면 `.exe`를 붙여 한 번 더.
  - 32비트로 빌드하면 System32가 SysWOW64로 바뀌어 보이지만 아이콘은 같다. 지금 csc 기본(anycpu)이면 64비트로 돈다.
- **없는 파일**: `File.Exists`/`Directory.Exists`가 거짓이면 `SHGFI_USEFILEATTRIBUTES`를 더해 확장자만으로 아이콘을 받는다(파일이 없어도 .xlsx면 엑셀 아이콘이 나온다) + "!" 표시. 확장자도 없으면 `E8A5` 빈 문서(text-3). 시안의 "축의금"은 확장자를 모르는 경우를 그렸다.
- 웹사이트(`http://`, `https://`)는 아이콘을 추출하지 않고 지구본. 파비콘은 쓰지 않는다.
- 네트워크 경로(`\\서버\...`)는 SHGetFileInfo가 몇 초씩 멈출 수 있다. UNC면 추출하지 말고 폴더/문서 글리프를 쓰거나 백그라운드에서 받아 `Invalidate()` 한다.
- 여러 동작(actions가 2개 이상)은 첫 동작 아이콘이 아니라 `E8C8`을 쓴다. 단, 동작이 1개면 그 동작 종류를 따른다.
- 높은 DPI에서는 SHGFI_LARGEICON이 32px이 아닐 수 있다(미확인). 지금 앱은 고정 px라 이번 범위 밖.

---

## B. 색 구분형

배치
- 색 띠: 위쪽 3px, 버튼 너비 전체, 둥근 모서리 안쪽으로 잘림.
- 종류 글자: left 7, top 7, 맑은 고딕 10px(7.5pt) **Bold**, 색 = 종류 색. 묶음은 "묶음"을 badge 색 Regular로(띠 없음).
- 라벨: top 19 ~ bottom 5 칸의 세로 가운데, 13px(9.75pt) Regular, 줄 간격 17, 최대 2줄.

색 토큰 (버튼 바탕·호버·눌림 대비, WCAG 기준)

| 종류 | 다크 | surface / hover / press 대비 | 라이트 | 흰 / hover / press 대비 |
|---|---|---|---|---|
| 프로그램 | #5AA9FF | 5.61 / 4.92 / 6.16 | #1F62D0 | 5.65 / 4.93 / 4.59 |
| 폴더 | #E5B93C | 7.43 / 6.52 / 8.17 | #9A6700 | 4.87 / 4.25 / 3.96 |
| 웹사이트 | #3CC7B0 | 6.55 / 5.75 / 7.20 | #0E7A6D | 5.22 / 4.56 / 4.24 |
| 단축키 | #B59CFF | 6.01 / 5.27 / 6.60 | #7A3FE0 | 5.81 / 5.07 / 4.72 |
| 텍스트 | #F28DB9 | 6.09 / 5.34 / 6.69 | #C0266D | 5.62 / 4.90 / 4.57 |
| 파일 (엑셀/워드/PPT/PDF/한글/파일) | #7CCB6E | 6.97 / 6.11 / 7.66 | #2E7D32 | 5.13 / 4.48 / 4.17 |
| 여러 동작 | #A0A0A0 | 5.27 / 4.62 / 5.79 | #6B665F | 5.69 / 4.97 / 4.63 |

- 모두 3:1 이상(종류 글자는 10px Bold라 4.5:1에 가까울수록 좋고, 라이트 폴더 눌림 3.96이 가장 낮다).
- 파일 계열 6종은 색 하나(초록)를 같이 쓰고 글자(엑셀/워드/PDF...)로 나눈다. 색을 6개 더 늘리면 서로 구분이 안 된다.
- 색각 이상: 파랑/보라, 초록/청록, 노랑/초록이 제1·2색각에서 비슷해 보일 수 있다. 그래서 종류 글자를 지우지 않고 남겼다. 색은 "빨리 훑기"용, 글자가 확실한 단서다.
- 강조색(다크 하늘색, 라이트 주황)은 종류 색으로 쓰지 않는다(선택·묶음 삼각형과 헷갈림). 라이트 폴더 #9A6700은 주황 강조와 가까운 편이라 삼각형과 붙는 일은 없지만 눈여겨볼 것.

GDI+ 구현 메모 (난이도: **쉬움**, 약 30줄)
- 둥근 경로로 `g.SetClip(path)` → `FillRectangle(brush, 0, 0, Width, 3)` → `ResetClip()`.
- 종류 → 색 매핑은 지금 종류 글자를 정하는 곳에서 같이 돌려준다. 다크/라이트 두 벌.
- 종류 글자 굵게: `new Font("Malgun Gothic", 7.5f, FontStyle.Bold)`.

---

## C. 미니멀 키캡형

지금 구성을 다듬은 것. 바뀐 점만:
- 종류 글자: left 7, top 6, 10px(7.5pt) Regular, badge 색(지금과 같은 색, 조금 더 작고 모서리에서 떨어지게).
- 라벨: 13px(9.75pt) Regular, 줄 간격 17. 종류 글자 아래 남은 칸(top 18 ~ bottom 4)의 세로 가운데. 지금처럼 버튼 전체 가운데에 두면 종류 글자와 두 줄 라벨이 붙어 보인다.
- 굵게 하지 않는다: 맑은 고딕 Bold는 80px 칸에서 "전체선택 복사" 같은 두 줄이 무거워지고, 강조(선택일 등)와 구분이 사라진다.
- 키캡 아래 테두리: 라이트 2px #CFCAC2(지금 B 토큰), 다크 2px **#161616**(새 토큰 `edge-dark`, 바탕 #202020보다 어둡게 해서 그림자처럼 보이게. 블러 그림자 아님).
- 호버: hover 바탕 + hover 테두리, 아래 테두리 그대로. 눌림: 아래 테두리 1px, 내용 1px 아래, 라벨 text-2.

GDI+ 구현 메모 (난이도: **쉬움**, 약 20줄)
- 아래 테두리: 둥근 사각형을 edge 색으로 먼저 채우고, 높이를 edge 두께만큼 줄인 둥근 사각형을 surface로 덮은 뒤 border 1px를 그린다.
- 라벨 칸: `new Rectangle(4, 18, 72, 58)`에 `TextRenderer.DrawText(..., WordBreak|HorizontalCenter|VerticalCenter|EndEllipsis)`. 눌림이면 `rect.Offset(0,1)`.
- 한 단어가 넘칠 때 12px로 줄이기: `TextRenderer.MeasureText(label, font13).Width > 72`이고 공백이 없으면 font12 사용.
- `DT_WORDBREAK`는 띄어쓰기 없는 긴 단어를 글자 단위로 끊는다(미확인: 한글 단어에서의 동작). 시안처럼 "x"만 다음 줄로 떨어지는 일을 막으려면 위 12px 규칙을 먼저 적용한다.

---

## 비교와 추천

| | A 아이콘형 | B 색 구분형 | C 미니멀 키캡형 |
|---|---|---|---|
| 한눈에 찾기 | 가장 빠름(모양) | 빠름(색) | 지금과 같음(글자) |
| 라벨 크기 | 12px | 13px | 13px |
| 구현 | 보통 (아이콘 추출·캐시·경로 찾기) | 쉬움 | 쉬움 |
| 위험 | 경로 해석·아이콘 핸들 관리 | 색이 많아 산만할 수 있음 | 거의 없음 |

**추천: A.** 버튼이 늘수록 글자를 읽는 것보다 모양을 보는 게 빠르고, 프로그램/파일 버튼은 Windows가 이미 아는 아이콘이라 사용자가 따로 배울 것이 없다. 위험한 부분(경로 해석, 없는 파일)은 위 순서대로 하면 막힌다. 구현을 미루려면 C를 먼저 넣고(쉬움, 지금 코드와 차이 작음) 나중에 A의 아이콘 칸만 더해도 된다. B는 A가 들어가면 색 정보가 겹치므로 A와 같이 쓰지 않는다.
