# Dice Dungeon 픽셀 아트 컨셉

기획서(v0.3)의 5스테이지 구성(일반 몹 4 + 보스 드래곤)과 장비 4부위에 맞춘 픽셀 아트 컨셉입니다.
`backgrounds/`, `monsters/`, `player/`, `items/`의 PNG는 **원본 해상도(게임용)** 이고, `preview/`에는 보기 편하도록 확대한 이미지와 시트·목업이 있습니다.

## 화면 목업 (스테이지별)
| | |
|---|---|
| ![](preview/mockup_stage1_x4.png) | ![](preview/mockup_stage2_x4.png) |
| ![](preview/mockup_stage3_x4.png) | ![](preview/mockup_stage4_x4.png) |
| ![](preview/mockup_stage5_x4.png) | |

목업에서는 장비를 하나씩 얻으며 외형이 바뀌는 모습도 함께 보여 줍니다(기획서 5.3).

## 배경 (320×180, 스테이지마다 어두워짐)
| 스테이지 | 파일 | 콘셉트 | 밝기 |
|:-:|---|---|:-:|
| 1 | `bg_stage1_gate.png` | 던전 입구 – 바깥 햇빛이 드는 이끼 낀 석벽, 나무 문 | 100% |
| 2 | `bg_stage2_corridor.png` | 횃불 회랑 – 기둥, 주사위 문장 깃발 | 80% |
| 3 | `bg_stage3_catacomb.png` | 지하 묘지 – 해골 벽감, 촛불, 쇠창살 문 | 60% |
| 4 | `bg_stage4_abyss.png` | 심연 동굴 – 보라 수정, 룬으로 봉인된 석문 | 40% |
| 5 | `bg_stage5_lair.png` | 용의 둥지 – 용암 폭포, 금화 더미, 거대한 철문(탈출구) | 20% |

![](preview/sheet_backgrounds_x2.png)

## 캐릭터
- 플레이어 전사(64×64, 오른쪽을 봄): `warrior_base.png`(장비 없음), `warrior_fullset_t1~t3.png`(1~3번 방어구 세트 + 철퇴/롱소드/룬 블레이드), `warrior_weapon_*.png`(무기별로 든 모습)
- 몬스터(64×64, 왼쪽을 봄): 고블린(스테이지 1) · 해골 병사(2) · 오크(3) · 서큐버스(4), 추가 후보 슬라임 `slime.png`
- 보스: 붉은 용(128×128, 정면을 봄) `red_dragon_boss.png`

![](preview/sheet_characters_x4.png)

## 장비 아이콘 (32×32)
| 부위 | 1 | 2 | 3 |
|---|---|---|---|
| 투구 `helmet_*` | 가죽 두건 | 강철 투구 | 깃털 장식 기사 투구 |
| 상의 `armor_top_*` | 가죽 조끼 | 사슬 갑옷 | 황금 테두리 판금 흉갑(+망토) |
| 하의 `armor_bottom_*` | 가죽 바지 | 강철 정강이 갑옷 | 황금 판금 다리 갑옷 |

무기 `weapon_*` (5종): 강철 롱소드 `longsword` · 룬 블레이드 `runeblade` · 철퇴 `mace` · 활 `bow` · 쌍단검 `dual_daggers`

![](preview/sheet_items_x6.png)

무기를 든 전사:

![](preview/sheet_warrior_weapons_x5.png)

> 기획서에서는 부위마다 장비가 하나씩이므로, 방어구 1~3번과 무기 5종은 디자인 **후보안**입니다. 등급(희귀도)이나 무기 종류로 써도 됩니다.

## 다시 만들기
이미지는 모두 코드로 생성합니다. 색이나 형태를 바꾸려면 `_generator/gen.cs`를 고친 뒤 다음 명령을 실행하세요(.NET 10 이상).
```
cd Art/Concept/_generator
dotnet run gen.cs -- ..
```
