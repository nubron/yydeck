# DEX UI 디자인 명세

대상: `Dex.cs` (WinForms, .NET Framework 4.8, csc 단일 파일). 외부 라이브러리 없음, 맑은 고딕 기준, WS_EX_NOACTIVATE 유지, Windows 11.
시안: `mockup-a.html/png`(A 그래파이트), `mockup-b.html/png`(B 페이퍼 키캡). HTML은 `build.py`가 `template.html`에 토큰을 넣어 만든다.
계절 테마 8벌(봄·여름·가을·겨울 × 밝음·어두움)과 장식·목록 그림은 `seasons/seasons-spec.md`(v5)가 기준이다. 이 문서의 A·B는 메뉴의 [기본] 테마로 남는다. 화면: `screens/v25/`.
모든 치수는 96 DPI(배율 100%) 기준 px이다. WinForms 픽셀과 같다.

---

## 1. 두 방향

| | A. 그래파이트 (추천) | B. 페이퍼 키캡 |
|---|---|---|
| 한 줄 요약 | Win11 다크 제목 표시줄과 이어지는 무채색 바탕에 하늘색 강조 한 가지 | 미색 바탕, 흰 키캡 버튼(아래 테두리 2px), 주황 강조 |
| 어울리는 상황 | 늘 떠 있는 창, 투명도를 낮춰 쓸 때, 다크 앱 위 | 밝은 문서·브라우저 위, 낮에 쓸 때 |
| 약점 | 밝은 화면 위에서는 덩어리처럼 보임 | 투명도 60% 아래에서 흐려 보이고 눈에 띔. 다크 모드 사용자와 안 맞음 |

**추천: A.** 늘 위에 떠 있는 작은 도구창은 주변을 가리지 않아야 하고, 투명도 슬라이더를 쓰면 어두운 쪽이 덜 거슬린다. 제목 표시줄을 DWM으로 같은 색(#202020)으로 맞추면 창 전체가 한 덩어리로 보인다. 지금 디자인(24/48/70 회색)에서 가장 적게 바꾸고 가장 크게 나아지는 길이기도 하다.

---

## 2. 색 토큰

WinForms에서는 `Color.FromArgb(r,g,b)`로 쓴다.

| 토큰 | 쓰임 | A 그래파이트 | B 페이퍼 키캡 |
|---|---|---|---|
| bg | 창 배경, 제목 표시줄 색 | #202020 (32,32,32) | #F7F5F2 (247,245,242) |
| card | 달력·일정 카드 | #272727 (39,39,39) | #FFFFFF |
| surface | 버튼 기본 | #2D2D2D (45,45,45) | #FFFFFF |
| list | 일정 목록 바탕 | #232323 (35,35,35) | #FAF9F7 (250,249,247) |
| input | 입력칸 바탕 | #1C1C1C (28,28,28) | #FFFFFF |
| border | 기본 테두리, 구분선 | #383838 (56,56,56) | #E3DFD9 (227,223,217) |
| border-strong | 뒤로 버튼 점선 | #4A4A4A (74,74,74) | #C9C4BC (201,196,188) |
| edge | 버튼 아래 테두리 | border와 같음, 1px | #CFCAC2 (207,202,194), **2px** |
| frame | 창 외곽선, 메뉴 테두리 | #3A3A3A (58,58,58) | #D6D2CC (214,210,204) |
| text | 글자 | #F3F3F3 (243,243,243) | #1F1D1A (31,29,26) |
| text-2 | 보조 글자(요일, 시각, %) | #A0A0A0 (160,160,160) | #6B665F (107,102,95) |
| text-3 | 흐린 글자(다른 달 날짜, 자리표시) | #5F5F5F (95,95,95) | #B3ADA4 (179,173,164) |
| icon | 단축키 버튼 글리프 아이콘(웹사이트·단축키·텍스트·여러 동작·묶음). 눌림·뒤로는 text-2, 없는 파일은 text-3 | #C8C8C8 (200,200,200) | #5A554E (90,85,78) |
| accent | 강조(선택일, 추가 버튼, 슬라이더, 폴더 표시) | #60CDFF (96,205,255) | #C2410C (194,65,12) |
| on-accent | 강조 위 글자 | #002A3D (0,42,61) | #FFFFFF |
| hover | 호버 바탕 | #363636 (54,54,54), 테두리 #454545 | #F3EFE9 (243,239,233), 테두리 #D6D0C7 |
| press | 눌림 바탕 (글자는 text-2) | #262626 (38,38,38) | #ECE7E0 (236,231,224) |
| on-bg / on-border / on-text | 토글 켜짐, 점심 배지 | #173445 / #2A607D / #BFEBFF | #FBE9DF / #EBB89C / #9A3412 |
| dinner-bg / dinner-border / dinner-text | 저녁 배지(점심의 강조색과 구분되는 보라) | #2E2442 / #5B4A86 / #D9CCFF | #ECEAFB / #B9B2EC / #4A3AA8 |
| todo-bg / todo-border / todo-text | 입력줄 [할일] 기본 켜짐(점심·저녁과 구분되는 무채색. surface와 구분되는 바탕, 테두리는 점심·저녁 테두리처럼 연하게(바탕 대비 다크 1.9:1, 라이트 1.6:1), 글자 = text) | #404040 / #6A6A6A / #F3F3F3 | #DEDBD6 / #B3ADA4 / #1F1D1A |
| row-sel | 일정 목록 선택 행 | #30404A (48,64,74) | #FBE9DF |
| track | 슬라이더 빈 트랙 | #454545 | #E3DFD9 |
| sun / danger | 일요일·휴일 날짜 글자, 메뉴 "종료" | #FF9B8F (255,155,143) | #C2410C / #B42318 |
| overdue | 달력 경고 점(지난 날짜에 미완료가 남음) | #FF9B8F (danger와 같음) | #86198F (134,25,143) 진한 자주. 흰 카드 대비 8.2:1, accent와 ΔE76 95 (#B42318은 accent와 ΔE76 14로 구분이 어려웠음) |

규칙: 강조색은 한 가지만 쓴다. "켜짐"은 색만으로 구분하지 않고 점(●/○)이나 모양(제목줄 [고정]은 잠긴/열린 자물쇠)도 함께 바꾼다.

---

## 3. 글꼴

- 한글: 맑은 고딕(`Malgun Gothic`). 설치된 굵기는 Regular, Bold, Semilight뿐이므로 Regular/Bold만 쓴다.
- 숫자(달력 날짜, 시각, %)는 `Segoe UI`가 더 단정하다. 단순하게 가려면 모두 맑은 고딕으로 해도 된다.

| 쓰임 | 크기(px / WinForms pt) | 굵기 |
|---|---|---|
| 단축키 버튼 라벨 | 12px / 9pt, 줄 간격 15px, 최대 2줄. 띄어쓰기 없는 긴 한 단어는 11px / 8.25pt로 줄여 보고 그래도 넘치면 … | Regular |
| 아이콘 글리프 | Segoe Fluent Icons(없으면 Segoe MDL2 Assets). 단축키 버튼 22px, [+] 칸 20px, 제목줄·입력줄 아이콘 버튼 16px | - |
| 도구줄·일반 버튼·목록·메뉴 | 12px / 9pt | Regular |
| 달력 월 제목, 일정 날짜 제목 | 13px / 9.75pt | Bold |
| 요일, 시각, %, 보조 글 | 11px / 8.25pt | Regular |
| 일정 있는 날 | 12px / 9pt | **Bold** + 날짜 아래 4px 강조색 점 |

---

## 4. 간격·크기·모서리

- 창 바깥 여백(pad) 8, 요소 사이 간격(gap) 6, 큰 덩어리(도구줄/격자/달력/일정) 사이 8.
- 창 클라이언트 너비 = 8 + 4×80 + 3×6 + 8 = **354px**. 도구줄·달력·일정 영역도 이 너비(안쪽 338px)에 맞춘다.
- 제목줄 높이 28: [달력] 30, [자물쇠] 30, 슬라이더 60, [–] 28, [×] 28.
- 단축키 버튼 80×64(가로 `buttonSize`, 세로 그 0.8배). 아이콘 24×24는 가로 가운데 top 5, 라벨은 left/right 4, top 31, 줄 간격 15로 두 줄이면 31~61.
- 달력: 셀 높이 30(+위아래 1), **6주 고정**(달이 바뀌어도 창 높이 그대로). 머리줄 26, 요일줄 22. 카드 높이 약 250.
- 일정: 행 높이 28, 보이는 행 4개(카드 199, 목록 상자 120 = 4 + 28×4 + 4, 목록 112), 입력줄 높이 28, [할일] 44, 입력칸 164, [붙여넣기] 30, [↻] 30, [+] 30(사이 간격 6).
- 모서리: 작은 것(도구줄 버튼, 입력칸, 달력 셀, 목록 행) 4 / 단축키 버튼 6 / 카드 8 / 창은 Win11 기본 둥근 모서리.
- 펼침 상태 전체 창 높이: 주 보기 569px(제목줄 0~42, 달력 카드 42~142, 할 일 카드 150~349, 덱 357~561, 버튼 3줄 기준), 월 보기 729px.

---

## 5. 구성 요소와 상태

### 단축키 버튼
| 상태 | A | B |
|---|---|---|
| 기본 | surface + border 1px | 흰 바탕 + border 1px + 아래 edge 2px (키캡) |
| 아이콘 | 프로그램·파일·폴더는 Windows 아이콘(SHGetFileInfo 32px를 24px로 줄임), 나머지는 icon 색 글리프 | 같음 |
| 호버 | hover 바탕, 테두리 한 단계 밝게 | hover 바탕 |
| 눌림 | press 바탕, 글자 text-2 | press 바탕, 아래 테두리 1px로 줄고 글자 1px 아래로 (눌린 느낌) |

- **폴더**: 라벨 뒤 "▶" 글자를 붙이는 대신 오른쪽 아래(right 7, bottom 6)에 강조색 작은 삼각형(5×8)을 그린다. 라벨이 두 줄이어도 자리를 안 먹는다.
- **아이콘**(`deck/deck-spec.md` A안): 웹사이트 E774, 단축키 E765, 텍스트 E8BD, 여러 동작 E8C8, 묶음 E8A9, 뒤로 E72B, [+] E710, 없는 파일·알 수 없는 파일 E8A5(text-3), 네트워크 경로는 추출하지 않고 E8A5(확장자 있음)/E8B7(폴더). 종류 글자는 없애고 툴팁 "종류 · 대상"으로 보인다.
- **없는 파일**: 확장자 아이콘(없으면 E8A5) + 오른쪽 위(right 6, top 6) 지름 14 danger 원에 bg 색 "!"(Segoe UI Bold 10px), 라벨 text-2.
- **뒤로**: 바탕 없음 + border-strong 점선 테두리, 왼쪽 화살표 글리프 + "뒤로", 둘 다 text-2. 일반 버튼과 한눈에 구분된다.

### 도구줄 토글
- [위에 표시], [위치 잠금]: 꺼짐 = surface + 빈 점(○), 켜짐 = on-bg/on-border/on-text + 강조색 찬 점(●).
- [달력]: 30×28 아이콘 버튼(E787). 펼쳐져 있으면 on-bg/on-border 바탕 + on-text 글리프, 접혀 있으면 surface + text-2 글리프. 툴팁 "캘린더 펼치기/접기".
- 제목줄 배치: 이름은 왼쪽, [달력 30][자물쇠 30][슬라이더 60]은 서로 2px 간격, 슬라이더와 [– 28] 사이 6, [–]와 [× 28] 사이 2, 오른쪽 여백 4(x: 달력 162, 자물쇠 194, 슬라이더 226, – 292, × 322). 그 사이 빈 곳(이름 끝 70 ~ 162, 92px)을 끌어서 창을 옮긴다. 화면: `screens/v24-titlebar-dark.png`(위부터 평소 / [–] 호버 / [×] 호버).
- [–] 트레이로 최소화: [×]와 같은 모양(평소 바탕 없음, text-2 가로선 9px·1.5px). 호버·눌림은 hover·press 바탕 + text 선(danger 아님). 툴팁 "트레이로 최소화".
- 투명도 슬라이더: 너비 60, 트랙 4px(track), 채움 accent, 손잡이 지름 14 원(가운데 bg, 테두리 3px accent). 숫자(%)는 표시하지 않는다.

### 달력
- 머리줄: "2026년 10월"(Bold) 왼쪽, [오늘] [◀] [▶] 오른쪽, 바탕 없는 아이콘 버튼(호버 때만 바탕).
- 요일줄: text-2, 일요일만 sun 색.
- 날짜: 다른 달은 text-3. 오늘 = accent 1px 테두리. 선택일 = accent 채움 + on-accent 글자. 일정 있는 날 = Bold + 아래 점.

### 일정 영역
- 제목 "10월 15일 목요일"(Bold) + "일정 3개"(text-2).
- 목록: list 바탕, 행 왼쪽 체크박스. 시각도 다른 글자와 같은 색(text)으로 그린다. 순서는 미완료 → 완료 묶음, 각 묶음 안에서 점심 → 저녁 → 시각순 → 나머지.
- 점심 배지: "점심"으로 시작하는 항목 앞에 높이 16, 모서리 8의 작은 둥근 배지(on-bg 바탕, on-border 테두리, on-text 글자, 7.5pt). 완료 항목은 list 바탕, border 테두리, text-3 글자.
- 저녁 배지: "저녁"으로 시작하는 항목. 점심 배지와 같은 모양에 dinner-bg / dinner-border / dinner-text. 글자 대비 다크 약 10:1, 라이트 약 7:1. 완료 항목은 점심과 같게 흐리게.
- 입력줄: [할일](순환 버튼 44×28, 누를 때마다 할일 → 점심 → 저녁 → 할일. 세 상태 모두 켜짐. 할일(기본) = todo-bg/todo-border + "할일" todo-text, 점심 = on-bg/on-border + "점심" on-text(점심 배지 색), 저녁 = dinner-bg/dinner-border + "저녁" dinner-text(저녁 배지 색). 툴팁 "지금: 할일/점심/저녁" + "누르면 할일 → 점심 → 저녁". 화면: `screens/v20-row-dark.png`, `v20-row-light.png`) + 입력칸(자리표시 "새 할 일 입력", 점심·저녁 상태에서는 "점심 약속 상대"/"저녁 약속 상대"이고 커서가 있어도 보임. 포커스 시 아래 테두리 2px accent) + [+](accent 채움 30, E710 on-accent, 수정 중에는 ✓ E73E. 툴팁 "추가"/"저장"). [삭제] 버튼은 없애고 항목 우클릭 메뉴로 옮겼다.
- 반복 일정: 입력칸과 [+] 사이에 [↻](30×28 아이콘 버튼, E8EE RepeatAll 16px). 반복을 골라 두었거나 반복 항목을 수정 중이면 on-bg/on-border 켜짐 바탕 + on-text 글리프, 아니면 surface + text-2. 툴팁 "반복: 매주 일요일 · 2026년 12월 31일까지" / "반복: 없음" / "반복 전체 수정 중: …". 누르면 메뉴(체크 여백 있음, 지금 규칙에 accent ✓): 반복 없음 / 매일 / 평일(월~금) / 매주 X요일 / 매월 N일 / 매년 M월 N일 / 구분선 / 종료일 설정… / 종료일 없음. 입력줄이 좁아지면 입력칸만 줄인다(222 → 186 → 150, [할일]이 44로 줄어 164).
- 회의 일정 붙여넣기: [↻] 왼쪽에 [붙여넣기](30×28 아이콘 버튼, E77F Paste 16px, surface + text-2, 툴팁 "회의 일정 붙여넣기"). 붙여넣기 창은 테마 대화상자(너비 360, 여백 12): 여러 줄 입력칸 하나(input 바탕, 6줄 높이 = 글꼴 높이×6 + 12, 세로 스크롤바는 다크면 DarkMode_Explorer, 포커스 시 아래 2px accent, 클립보드 글자를 채우고 커서는 끝. 더블클릭은 단어 대신 전체 선택(WM_LBUTTONDBLCLK를 기본 처리에 넘기지 않음). 비어 있어도 자리표시 없음) / 8px 아래 해석 결과 한 줄(12px text, 높이 20, "→ 10월 2일(금) 14:00 MPIS 회의 (702-1호)", 덧붙임 "(선택한 날짜)" "· 휴일이라 알림 없음" "· 요일이 글과 다름". 넘치면 덧붙임 앞을 …로 줄이고 툴팁에 전체) / 12px 아래 오른쪽 [저장](accent, Ctrl+Enter. 칸이 비면 꺼짐: surface 바탕 + text-3 글자) [취소](Esc). 화면: `screens/v18-paste-dark.png`, `v18-paste-light.png`.
- 반복 항목 행: 줄 오른쪽 끝(right 8)에 E8EE 12px 글리프(text-2, 완료는 text-3), 글자는 그 앞 6px에서 …로 줄인다. 마우스가 올라간 줄은 같은 자리에 [✕](E711 12px, text-2, ✕ 위면 danger)를 그린다(반복 항목은 ↻ 대신). 누르는 범위는 줄 오른쪽 26px. 누르면 [삭제]와 같다(더블클릭의 두 번째 누름은 무시). 목록을 벗어나면 지운다. 화면: `screens/v16-hover-delete-dark.png`. 우클릭 메뉴는 [수정] [내일로 미루기] [다른 날로 옮기기] / [반복 변경 ▸](하위 메뉴, ✓) [종료일 설정…] [종료일 없음] / [삭제]. 일반 항목은 반복 하위 메뉴 대신 [반복으로 바꾸기 ▸].
- 다른 날로 옮기기(시안 없음, 화면 `screens/v27/move/`): 완료 상태 유지, 보던 날짜 유지, 반복은 이번만(skip + 대상 날짜에 일반 항목).
  - 끌어다 놓기: 체크박스·✕ 밖에서 누른 채 SystemInformation.DragSize 밖으로 움직이면 시작. 커서 SizeAll(이동), 미리보기 그림 없음. 놓을 날짜 칸에 칸 바깥 2px accent 테두리(Inflate 1·2, 선택일 채움 위에서도 보임). 칸 밖·Esc는 취소. 구현은 DoDragDrop 없이 목록의 마우스 캡처 그대로: 끄는 동안 WM_MOUSEMOVE·WM_TIMER를 ListBox에 넘기지 않아 그리기 끄기(WM_SETREDRAW)·선택 따라가기·자동 스크롤이 없다.
  - [다른 날로 옮기기]: 날짜 고르기 모드. 카드 보조 글 자리에 "옮길 날짜를 고르세요 · Esc 취소"(11px text-2), [☐ 휴일] 숨김. 날짜 칸 클릭 = 옮기기, 머리줄은 평소대로, 끝나면 원래 날짜로. Esc·달력 밖 클릭은 취소.
- 종료일 설정 창: 테마 대화상자(너비 300), CalendarView 월 보기 + 안내 2줄(11px text-2, 시작일보다 앞을 고르면 danger 색 안내) + [확인](accent) [취소]. 반복 삭제는 같은 테마의 선택 창(너비 320): 안내 글 + [이번만 삭제] [전체 삭제] [취소].
- 달력 점: 반복도 세지만 경고 점(overdue)은 일반 항목의 지난 미완료만 본다. 반복이 끝이 없을 수 있어서 보이는 칸(주 7, 월 42)만 계산한다.
- 휴일: 카드 제목줄 오른쪽 끝(right 12)에 [☐ 휴일]. 목록 체크박스와 같은 14×14 모서리 3(꺼짐 text-2 테두리, 켜짐 accent 채움 + on-accent ✓) + 4px + "휴일"(11px, 꺼짐 text-2 / 켜짐 text. 글자 모양의 세로 가운데를 체크박스 가운데에 맞춤, `screens/v16-holiday-zoom.png`). "할 일 N개 · 완료 M"은 그 앞 8px에서 끝난다. 휴일 날짜 숫자는 sun 색(선택일·오늘·다른 달 표시가 먼저). 휴일에는 반복을 목록·개수·점에서 뺀다. 화면: `screens/v14-holiday-dark.png`, `v14-holiday-light.png`.
- 일정 검색(시안 `mockups/search/search.html`, 화면 `screens/v27/search/`): Ctrl+F(창 활성 시)·기본 메뉴 맨 위 [일정 검색]. 할 일 카드 안에서만 바뀐다.
  - 검색칸: 입력칸 자리 그대로(너비 164). 테두리 1px accent + 아래 2px accent, 왼쪽 돋보기 E721 12px(text-2, x 7), 안내 "일정 검색"(text-3, 커서가 있어도 보임) 글자는 x 25부터, 오른쪽 ✕ E711 10px(text-2, right 6, 누르는 범위 오른쪽 22px = 검색 닫기).
  - 입력줄 버튼 [할일][붙여넣기][↻][+]: 자리 그대로 꺼짐(surface 바탕 + text-3 글자·글리프). 카드 제목 "일정 검색" + 보조 "모든 날짜" / "N개", [☐ 휴일] 숨김.
  - 결과 행(28): 체크박스 칸에 날짜 배지(x 6, y 6, 54×16, 모서리 4, border-strong 1px, 11px text-2: Segoe UI "10/06" + 3px + 맑은 고딕 "월"). 오늘은 "오늘"(accent). 반복은 ↻ E8EE 10px + 규칙(매일 · 평일 · 매주 수 · 매월 12일 · 매년 3/15), 54에 안 들어가면 배지만 넓힘. 내용은 x 66부터(점심·저녁 배지는 평소처럼 그 뒤). 반복 줄 오른쪽 ↻·호버 ✕는 없음.
  - 순서: 오늘 포함 앞으로(가까운 순) → 지난(최근 순), 같은 날짜 안은 평소 정렬. 지난 쪽 첫 줄 위에 1px 구분선(border-strong, x 6~right 6, 줄 높이에 포함). 지난 줄은 내용 text-2, 배지 text-3 + border. 완료 줄은 내용 text-3 + 취소선, 배지 text-3 + border. 반복 줄은 취소선 없음.
  - 일치 글자: accent + Bold(완료 줄은 Bold만, text-3). 비교는 공백 제거 + 소문자이고, 강조 범위는 원문 위치로 되돌린다(사이 공백 포함).
  - 선택 행 row-sel. 결과가 4개를 넘으면 목록 높이(112) 그대로 스크롤. 장식 그림은 평소처럼 목록 바탕 다음, 행·안내 글 전에 그린다.
  - 빈 검색 / 결과 없음 안내: 목록 위 34부터 두 줄(높이 18), 가운데 정렬. "찾을 글자를 입력하세요"(12px text-2) / "Enter 그 날짜로 이동 · Esc 닫기"(11px text-3). 결과 없음은 "‘워크숍’이 들어간 일정이 없습니다"(받침에 따라 이/가) / "완료·지난 일정까지 모두 찾았습니다".
- 회의 알림 창: 테두리 없는 테마 창(너비 280, 높이 108, bg 바탕, Win11 DWM 둥근 모서리 + frame 테두리, 안 되면 1px frame). 여백 12: "회의 알림"(11px accent) / "14:00 주간 회의"(16px Bold text, …로 줄임) / "20분 뒤 시작"(11px text-2) / 4px 아래 "알림창을 클릭하면 닫힙니다"(11px text-3, 높이 16). 버튼은 없다. 시작 20분 전에 뜬다. 작업 영역 오른쪽 아래(여백 12)에 뜨고 여러 개면 8px 간격으로 위로 쌓는다. TopMost, WS_EX_NOACTIVATE + WS_EX_TOOLWINDOW, ShowWithoutActivation(포커스·작업 표시줄 없음). 창 어디를 눌러도 닫힌다. 시작 시각에 "시작 시각이 됐습니다"로 바꾸고 안내 "알림창을 클릭하면 닫힙니다"는 그리지 않으며(창 높이 108 그대로라 쌓임 위치가 안 바뀜) 5초 뒤 닫는다(창마다 다음 시각에 맞춘 타이머). 화면: `screens/v20-alert-dark.png`(왼쪽 시작 전, 오른쪽 시작 시각).

### 우클릭 메뉴
- 바탕 menu 색, frame 테두리, 항목 높이 30, 좌우 여백 14. 호버 = hover 바탕(모서리 4).
- "일정 검색 / 구분선 / 설정 파일 열기 / 구분선 / [테마 ▸](계절 자동 / 구분선 / 봄 / 여름 / 가을 / 겨울 / 구분선 / 기본, 고른 항목에 accent ✓) / [장식 표시](체크) / 구분선 / 트레이로 최소화 / Windows 시작 시 자동 실행 / 구분선 / 종료". 종료만 danger 색. 버튼 메뉴는 [편집] [삭제] [앞으로] [뒤로] / 아래에 같은 항목.
- 자동 실행 체크 때문에 기본·버튼·트레이 메뉴는 체크 여백(ShowCheckMargin)을 둔다. 켜짐은 accent ✓(반복 메뉴와 같은 렌더러). 화면: `screens/v21-menu-dark.png`(왼쪽 기본 메뉴, 오른쪽 트레이 메뉴 켜짐).

### 트레이 아이콘
- 닭 아이콘(🐔 느낌, 왼쪽을 봄). 이모지 글꼴은 GDI+에서 흑백이라 도형으로 그린다. 16 단위 격자에 그려 16·32·48로 늘린다(각 크기를 따로 렌더링, 안티앨리어싱, PixelOffsetMode 기본).
  - 몸통: 흰 타원(2.5, 4.5, 12×10) + 회색 #8A8A8A 테두리(16px 1, 32px 1.5, 48px 2). 다크 작업 표시줄에서도 몸통 윤곽이 보이게 하는 선.
  - 볏: 빨강 #E5383B 원 세 개(4.0,2.5 지름 2.8 / 5.6,1.4 지름 3.2 / 7.6,2.2 지름 2.8). 턱볏: 같은 빨강 타원(3, 9, 2×2.5).
  - 부리: 주황 #FF9F1C 삼각형(3.5,6.5 / 0.5,7.75 / 3.5,9). 눈: #222222 원(5, 6, 지름 2). 날개: 회색 #A8A8A8 호(8.5, 8, 4×3.5, 10°~170°, 둥근 끝).
  - 테마와 무관한 고정 색(테마가 바뀌어도 다시 그리지 않음). HICON은 32bpp DIB에 알파를 그대로 넣어 CreateIconIndirect로 만든다(Bitmap.GetHicon은 반투명 가장자리가 어둡게 번짐). 화면: `screens/v24-chicken-icon.png`(다크 #202020·라이트 #F3F3F3 위, 16×8 / 32×4 / 48×3 확대 + 실제 크기).
- 쓰는 곳: 트레이(작은 아이콘 크기, 보통 16), 창 작은 아이콘 16(WM_SETICON ICON_SMALL), 큰 아이콘 32(시스템 아이콘 크기가 32보다 크면 48, ICON_BIG: 작업 표시줄·Alt+Tab). 닫을 때 모두 DestroyIcon.
- 트레이 규칙: 창이 보이는 동안은 트레이 아이콘을 숨기고(작업 표시줄 버튼이 대신함), 트레이로 최소화하면 창을 Hide(작업 표시줄 버튼도 빠짐)하고 트레이 아이콘을 보인다. 복원하면 다시 숨긴다.
- 툴팁 "YY DECK". 두 번 클릭은 복원. 우클릭 메뉴(테마 메뉴 색): 열기 / Windows 시작 시 자동 실행(✓) / 구분선 / 종료(danger).

### 작업 표시줄
- 창 스타일: WS_EX_APPWINDOW(작업 표시줄·Alt+Tab에 나옴) + WS_EX_NOACTIVATE 유지, WS_EX_TOOLWINDOW 없음, WS_MINIMIZEBOX(테두리 없는 창도 작업 표시줄 버튼으로 최소화를 받음).
- 작업 표시줄 버튼 클릭: 덱이 활성 창이면(입력칸에 쓰는 중) Windows가 SC_MINIMIZE를 보내고, 아니면 덱을 활성화하려 한다(WM_ACTIVATE, 비활성화되는 창이 작업 표시줄 Shell_TrayWnd / Shell_SecondaryTrayWnd). 둘 다 트레이로 최소화. 입력칸을 눌러 스스로 활성화할 때의 WM_ACTIVATE는 무시한다.
- SC_MINIMIZE는 진짜 최소화하지 않고 트레이로 보낸다. 다른 경로로 최소화되면(WM_SIZE SIZE_MINIMIZED, 예: Win+M) 감춘 뒤 Normal로 돌려 두어 복원 때 원래 자리에 뜬다. 숨긴 창이 SC_RESTORE를 받으면 복원.

---

## 6. WinForms 구현 메모

난이도: 쉬움(수십 줄 이하, 위험 없음) / 보통(새 컨트롤 클래스 하나, 50~150줄) / 어려움(손이 많이 가거나 동작이 깨질 위험).

| 항목 | 방법 | 난이도 | 판단 |
|---|---|---|---|
| 색·글꼴 교체 | 상수로 토큰 정의, `new Font("Malgun Gothic", 9f)` 등 | 쉬움 | 필수 |
| Win11 다크 제목 표시줄 | `DwmSetWindowAttribute`(dwmapi.dll P/Invoke)로 `DWMWA_USE_IMMERSIVE_DARK_MODE`(20)=1 (A만). Win11 22000+에서는 `DWMWA_CAPTION_COLOR`(35)=bg, `DWMWA_BORDER_COLOR`(34)=frame으로 제목 표시줄을 창 바탕과 같은 색으로. 색 값은 COLORREF(0x00BBGGRR). `OnHandleCreated`에서 호출 | 쉬움 | 필수. 효과가 가장 큼 |
| 창 둥근 모서리 | Win11은 보통 자동. 도구창이 각지면 `DWMWA_WINDOW_CORNER_PREFERENCE`(33)=2(ROUND) | 쉬움 | 각질 때만 |
| 버튼 호버·눌림 색(각진 버튼) | 지금 FlatStyle.Flat 그대로 `FlatAppearance.MouseOverBackColor`, `MouseDownBackColor`, `BorderColor` 지정 | 쉬움 | 1단계로 먼저 |
| 둥근 단축키 버튼 + 폴더 삼각형 + 뒤로 점선 + B의 키캡 아래 테두리 | `Control`을 상속한 `DeckButton` 하나를 owner-draw. `SetStyle(UserPaint\|AllPaintingInWmPaint\|OptimizedDoubleBuffer\|ResizeRedraw)`, `SetStyle(Selectable,false)`(포커스 사각형·포커스 이동 없음), `OnMouseEnter/Leave/Down/Up`에서 상태 바꾸고 `Invalidate()`. `GraphicsPath`로 둥근 사각형, `SmoothingMode.AntiAlias`, 글자는 `TextRenderer.DrawText`(WordBreak\|HorizontalCenter\|VerticalCenter, `\n` 두 줄 그대로 됨). 클릭은 `OnMouseUp`에서 커서가 안에 있을 때 `OnClick`. 모서리 바깥은 부모 BackColor로 먼저 칠한다 | 보통 | 권장. 도구줄 토글·추가/삭제 버튼도 같은 클래스로 그리면 한 번에 해결 |
| 토글 켜짐 표시(●/○) | 위 DeckButton에 `bool Checked` 속성 추가, 원 하나 더 그림 | 쉬움(DeckButton이 있으면) | 권장 |
| 투명도 슬라이더 | 기본 TrackBar는 visual style 때문에 BackColor 말고는 색을 못 바꾼다(밝은 손잡이가 그대로). `Control` 상속 `Slider`를 직접 그림: 트랙·채움·원, `OnMouseDown/Move`에서 값 계산, `ValueChanged` 이벤트 | 보통(약 60줄) | 권장. 다크 디자인에서 가장 튀는 부분 |
| 달력 | MonthCalendar는 visual style이 켜져 있으면 BackColor/TitleBackColor 등이 무시되고 크기·셀 모양을 못 바꾼다. `SetWindowTheme(handle,"","")`로 끄면 색은 먹지만 옛 Win95 모양이 된다. `BoldedDates`만은 그대로 됨. 시안처럼 하려면 `Control` 상속 `CalendarView`를 직접 그림: 7×6 셀, 머리줄 버튼 영역 3개, 클릭 hit-test, `SelectedDate`·`DateChanged`, 일정 있는 날 집합 | 보통~어려움(약 150줄) | 권장. 단 비용을 줄이려면 1단계는 MonthCalendar 유지 + 둘레만 카드로 감싸고, 2단계에서 교체 |
| 일정 목록 | `ListBox` `DrawMode.OwnerDrawFixed`, `ItemHeight=28`, `BorderStyle.None`, `DrawItem`에서 막대·시각·글자. 바깥 Panel이 테두리·둥근 모서리 담당 | 쉬움~보통 | 권장 |
| 목록 스크롤바 다크 | `SetWindowTheme(listBox.Handle, "DarkMode_Explorer", null)` (문서화 안 된 테마 이름, Win10 1809+/Win11에서 동작) | 쉬움 | A만. 안 되면 무시 |
| 입력칸 | `TextBox` `BorderStyle.None`, BackColor=input, 높이를 맞춘 Panel 안에 넣고 Panel이 테두리·아래 강조선(포커스 시) 그림. 자리표시 글자는 `EM_SETCUEBANNER`(SendMessage 0x1501) | 보통 | 권장. 자리표시는 쉬움 |
| 우클릭 메뉴 색 | `menu.Renderer = new ToolStripProfessionalRenderer(new DarkColors())`, `ProfessionalColorTable`에서 MenuItemSelected, MenuBorder, ToolStripDropDownBackground, ImageMarginGradient*, SeparatorDark 재정의. 글자색은 항목 ForeColor | 쉬움~보통 | 권장 |
| 메뉴 둥근 모서리·호버 둥근 바탕 | 렌더러 `OnRenderMenuItemBackground`에서 둥근 사각형 / 드롭다운 창에 DWM 모서리 속성 | 보통 | **생략 권장**(사각형이어도 충분) |
| 일정 있는 날 아래 점 | 직접 그린 달력에서 `FillEllipse` 4×4 | 쉬움 | 직접 그린 달력이면 같이 |
| 호버·펼침 애니메이션(페이드, 달력 슬라이드) | Timer로 보간 | 보통 | **생략 권장** |
| 그림자, 블러, Mica/아크릴 배경 | `DWMWA_SYSTEMBACKDROP_TYPE`(38)는 투명도(Opacity)·직접 칠한 배경과 충돌하고 도구창에서 결과가 일정하지 않음 | 어려움 | **생략 권장**(시안에도 없음) |
| 높은 DPI(125%, 150%) | 지금 고정 px. `AutoScaleMode.Dpi` 또는 매니페스트 PerMonitorV2 + 치수에 배율 곱하기 | 보통 | 이번 범위 밖. 흐릿하면 따로 |

### 구현 순서 제안
1. 색·글꼴 상수 + DWM 제목 표시줄 + FlatAppearance 호버/눌림 색 + 메뉴 렌더러 (쉬움만, 이것만으로 체감 70%).
2. DeckButton(둥근 버튼, 토글 점, 폴더 삼각형, 뒤로 점선) + Slider.
3. CalendarView + 일정 목록/입력칸 마무리.

### 주의: WS_EX_NOACTIVATE와 입력칸
- 창이 활성화되지 않으므로 **TextBox를 클릭해도 키보드 입력이 들어가지 않는다**(디자인이 아니라 동작 문제지만 일정 입력 기능이 이 때문에 막힐 수 있다). 해결 예: 입력칸을 클릭할 때만 `Activate()`/`SetForegroundWindow`로 잠깐 활성화하고 입력 후(Enter, 포커스 잃음) 이전 창으로 돌려준다. 현재 Dex.cs에는 TextBox가 아직 없어 확인하지 못했다.
- owner-draw 컨트롤은 `Selectable=false`로 두면 클릭해도 포커스를 가져가지 않아 NOACTIVATE와 잘 맞는다. 표준 Button/TrackBar는 포커스 사각형이 생길 수 있다.
- `Opacity`를 낮추면 B(밝은 색)는 뒤 화면과 섞여 흐릿해진다. A가 유리한 이유 중 하나.
