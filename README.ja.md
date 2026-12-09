# Soul-like — アクションRPG プロトタイプ（Unity 6）

**ステータス：開発中 — プレイ可能なプロトタイプ v0.1**

[English README](README.md)

Unity 6（URP）で制作している三人称ソウルライク・アクションゲームです。
篝火、ショートカットでつながる短いダンジョン、スケルトンの守備隊、2 フェーズのボス戦、
そしてスタミナ・体幹（ポイズ）・バックスタブ・打撃感を軸にした戦闘システムを実装しています。

<!-- 自分の動画・GIF に差し替えてください -->
> **プレイ動画：** _YouTube / Bilibili のリンク_
>
> **ダウンロード（Windows）：** [Releases](../../releases) を参照

<!-- ![combat](Docs/combat.gif) -->
<!-- ![boss](Docs/boss.gif) -->

---

## 主な機能

### 戦闘
- 弱攻撃 3 段コンボ、強攻撃、ダッシュ中のジャンプ攻撃、盾を崩す蹴り
- 投げナイフ：所持数に限りあり（篝火で補充）、正面の敵を自動で狙う（弓兵の構えを中断できる）
- 攻撃・ローリング・ガード・ダッシュでスタミナを消費、ローリングの無敵時間
- 盾ガード（スタミナ削り、ガードブレイクあり）
- **バックスタブ**：敵の背後から攻撃すると位置を吸着し、敵を拘束 → 刺突 → ダウン → 起き上がり
- 対象切り替え付きの**ロックオン**カメラ

### 敵
- ステートマシン AI：待機 → 追跡／回り込み → 攻撃 → 怯み → 持ち場に戻る
- データ駆動の攻撃パターン（予備動作／攻撃判定／硬直、踏み込み、遠距離からの飛びかかり、ディレイ攻撃）
- **体幹（ポイズ）**＋敵ごとの被弾リアクション：
  軽いスケルトンは毎ヒット怯み、重い敵は攻撃中スーパーアーマー
- **ダウン値**：短時間に一定以上のダメージを受けると後方へ吹き飛んでダウン。
  倒れるアニメーションは「体が倒れ始めるフレーム」から再生
- 被弾材質（骨／肉／金属）によって効果音とパーティクルを切り替え
- 敵のバリエーション：剣士（途中で止まる連撃、ランダムなディレイ、バックステップ回避＋反撃）、
  盾兵（正面の攻撃をガード、ガード後にシールドバッシュで反撃、ガード耐久、蹴りでガード崩し）、
  狂戦士（普段は脆いが、咆哮すると赤く光って怯まない 4〜5 連撃・跳び斬りを繰り出し、その後息切れする。距離を取ってから反撃）、
  弓兵（重力のある矢、距離を取る）、巨漢。近くで回復薬を飲むと敵が一気に攻めてくる

### ボス「Bone Warden, the Ossuary King（骨の守護者）」
- 骨の山として眠っており、プレイヤーが入るとフォグゲートが閉じて起き上がる
- HP 50% で第 2 フェーズ：一度崩れて組み直し、速く・強くなり新技を使用
  （ディレイ叩きつけ、4 連撃、2 連続飛びかかり）、叩きつけで衝撃波
- ダメージ表示付きボス HP バー、2 レイヤーのアダプティブ BGM（第 2 フェーズの層がフェードイン）

### ワールド
- 篝火：休息（回復、回復瓶の補充、敵の復活）、ソウルでレベルアップ
- ソウルと血痕：死ぬとソウルを落とし、次の挑戦で回収できる
- はしご（昇降、滑り降り、上で乗り越え）、ショートカットの扉、フォグゲート、落下ダメージ
- 回復瓶：上半身だけで飲み、脚は歩き続ける

### 打撃感
- プレイヤーと敵の両方にヒットストップ、トラウマ方式のカメラシェイク
- コードで生成するパーティクル：火花、土煙、血、地形と衝突する骨片
- 移動距離に応じた足音、材質ごとのヒット音

---

## 技術的なポイント

- **アニメーションを解析するエディタ拡張**：ワンクリックで Mixamo のクリップを取り込み、データを*計測*します。
  手のボーンの動きから攻撃判定のタイミング、手と口の距離から飲むフレーム、
  ルートの高さカーブから倒れ始め、はしごの乗り越えで追従する移動カーブなど。
  ゲームのタイミングを手調整の数値ではなくアニメーションデータから求めています。
- **プロシージャルオーディオ**：効果音とボス BGM はすべて Python で合成
  （モーダル合成、フィルタードノイズ、畳み込みリバーブ）。[`Tools/Audio`](Tools/Audio) を参照。
- **コードによるレベル生成**：グレーボックスのレベル、敵、篝火、はしご、ボス部屋をエディタスクリプトで構築。
  レイアウトの変更がバージョン管理され、再現可能です。
- 新 Input System のみ使用、キーボード＆マウスとゲームパッドに対応。

### コード構成（`Assets/Scripts`）
| 分類 | ファイル |
|---|---|
| プレイヤー | `PlayerController`, `PlayerCombat`, `PlayerBlock`, `PlayerLockOn`, `PlayerHealing`, `PlayerStats`, `PlayerSouls`, `PlayerAnimator`, `ThrowingKnife` |
| 敵 | `EnemyAI`, `EnemyHealth`, `EnemyAnimator`, `BossFight`, `BonePile`, `EnemyArcher`, `ArcherIK`, `Arrow`, `EnemyShield`, `EnemyBerserker` |
| ワールド | `Bonfire`, `Ladder`, `ShortcutDoor`, `FogGate`, `Bloodstain`, `WorldReset`, `DamageZone`, `KillZone`, `ItemPickup` |
| 演出／カメラ | `GameFeel`, `FootstepAudio`, `ThirdPersonCamera` |
| UI | `UI/PlayerHUD`, `UI/BossHealthBar`, `UI/LevelUpMenu` |
| エディタ拡張 | `Editor/GreyboxLevelBuilder`, `Editor/PlayerAnimationSetup`, `Editor/EnemyAnimationSetup`, `Editor/EnemyMovesets`, `Editor/ArcherSetup`, `Editor/ShieldmanSetup`, `Editor/ZFightingFixer`, `Editor/GameFeelSetup` |

---

## 操作方法

| 操作 | キーボード／マウス | ゲームパッド |
|---|---|---|
| 移動 | WASD | 左スティック |
| カメラ | マウス | 右スティック |
| 弱攻撃 | 左クリック | RB / R1 |
| 強攻撃 | Shift + 左クリック | RT / R2 |
| ジャンプ攻撃 | ダッシュ中に強攻撃 | ダッシュ中に強攻撃 |
| 蹴り | W と攻撃を同時に押す | スティックを前に倒すと同時に攻撃 |
| 投げナイフ | F | Y / △ |
| ガード | 右クリック長押し | LB / L1 長押し |
| ローリング／ダッシュ | Space 短押し／長押し | B / ○ 短押し／長押し（ダッシュ：L3） |
| ロックオン | Q またはホイールクリック | R3 |
| 回復瓶 | R | X / □ |
| 調べる（篝火、はしご、扉、血痕） | E | A / × |
| 篝火から離れる | F | B / ○ |
| はしご | W / S で昇降、Space で滑り降り、E で手を離す | 左スティック、B / ○、A / × |
| マウスカーソル解放 | Esc | — |

---

## 今後の予定

- [ ] レベル拡張：細い橋の骨の穴、2 つ目の篝火がある礼拝堂、上層通路でつながるループ
- [ ] アイテム、隠し壁、任意エリア（エレベーターで降りる地下墓所と中ボス）
- [x] 新しい敵（盾持ちスケルトン、弓兵、狂戦士）
- [ ] タイトル画面、ポーズメニュー、設定
- [ ] セーブ機能
- [ ] グレーボックスのアート差し替え

---

## プロジェクトを開くには

- Unity **6000.6.10f1**、Universal Render Pipeline
- サードパーティ製アセットはライセンス上、元ファイルを再配布できないため**このリポジトリには含まれていません**。
  キャラクター付きで開くには：
  1. Mixamo：*Paladin J Nordstrom* と剣と盾のアニメーションパック
     （＋ Drinking, Climbing Ladder, Climbing To Top, Falling To Roll）→ `Assets/Animations/Mixamo/`
  2. Unity Asset Store：*Dungeon Skeletons*（demo）→ `Assets/DungeonCharacters/`
  3. Unity で順に実行：`Tools → Soul-like → Build Greybox Level`、
     `Setup Player Animation`、`Setup Enemy Animation`、`Setup Hit Feel and Sound`
- Releases の Windows ビルドにはすべて含まれており、そのまま遊べます。

## クレジット

- キャラクター・アニメーション：[Mixamo](https://www.mixamo.com)（Adobe）
- スケルトンの敵モデル：Dungeon Skeletons（demo）、Unity Asset Store
- 剣と盾のモデル：本プロジェクト用に Blender で制作
- コード、レベル、効果音、BGM：本プロジェクト用に制作
<!-- 任意：「AI によるコーディング支援（Claude）を利用して開発。ゲームデザイン・ディレクション・テストは本人。」 -->
