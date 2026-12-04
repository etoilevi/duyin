# Duyin

選択した漢字の読みを注音符號（ㄅㄆㄇㄈ）で表示する、タスクトレイ常駐の Windows アプリです。

## 使い方

1. `Duyin.exe` を起動すると、タスクトレイに「讀」アイコンが表示されます（Duyin＝讀音）。
2. 任意のアプリで漢字を選択し、**Ctrl+C を 2 回すばやく**（500 ms 以内）押します。
3. マウスカーソルの右上に、注音の小さなポップアップが表示されます。注音の上には元の漢字を小さく添え、その下の線で辞書と一致した語の範囲を示します。
   1 字ごとに読みが対応する語は字の真上に、候補が複数ある語や兒化の語は語全体をまとめて表示します。
   - Esc、またはポップアップの外をクリックすると閉じます。
   - ポップアップ表示中に Ctrl+C を押すと、注音をテキストでコピーできます。

トレイメニューの「Ctrl+C 1 回で表示」をオンにすると、**Ctrl+C 1 回**で表示します（中国語の文章をまとめて読むときなど）。
このときポップアップはフォーカスを取らないので、元のアプリでそのまま作業を続けられます。
次のキー入力（Ctrl+V など）やポップアップの外のクリックで閉じます。注音のコピーはできません。

トレイアイコンの右クリックメニューで、一時的な無効化・Windows 起動時の自動実行（スタートアップ登録）・辞書ファイルの選択・設定ファイルの編集と再読み込み・終了ができます。
トレイアイコンをダブルクリックしても、有効・無効を切り替えられます。無効にしている間は、アイコンが灰色になります。
辞書が見つからない・読み込めないなど問題があるときは、アイコンの背景が赤橙色になります（アイコンにマウスを重ねると内容を確認できます）。
スタートアップ登録は `HKCU\Software\Microsoft\Windows\CurrentVersion\Run` に `Duyin` という値で登録します。

ポップアップのフォントは Noto Sans TC です。インストールされていない場合は Microsoft JhengHei UI で表示します（設定で変更可）。

## 変換ルール

- 辞書は教育部《國語辭典簡編本》の「注音一式」を使います。
- 前方最長一致で語に分割します。辞書にない文字（かな、英数字、句読点など）はそのまま出力します。
- 読みの候補が複数ある語は `（ㄔㄤˊ／ㄓㄤˇ）` のように併記します（辞書の「多音排序」順）。
  變體注音のうち「又音」「語音」「讀音」も候補に加えます。
- 「一」「不」などの変調（變體類型「變」）は考慮せず、辞書の本来の声調を表示します。
- 注音は声調で色分けします。

  | 声調 | 色 |
  |---|---|
  | 一聲 | 赤 |
  | 二聲 ˊ | 緑 |
  | 三聲 ˇ | 青 |
  | 四聲 ˋ | 紫 |
  | 輕聲 ˙ | 灰 |

  色は設定ファイルで変更できます。

## 辞書データの準備

辞書データはリポジトリにも配布物にも含めていません。各自で以下からダウンロードしてください。

- 教育部 國語辭典簡編本 下載：
  https://language.moe.gov.tw/001/Upload/Files/site_content/M0001/respub/dict_concised_download.html
  （`dict_concised_2014_YYYYMMDD.zip`）

ダウンロードした zip（または中の xlsx）を次のいずれかに置くと自動で読み込みます。

- `Duyin.exe` と同じフォルダ、またはその下の `dict` フォルダ

見つからない場合は起動時にファイル選択ダイアログを表示します。選択したパスは設定ファイルの `dictionaryPath` に保存されます。

## 設定ファイル

`%LOCALAPPDATA%\Duyin\settings.json` です。初回起動時に既定値で作成されます。
トレイメニューの「設定ファイルを開く」で編集し、「設定を再読み込み」で反映します（再起動は不要）。
値が不正な場合は既定値を使います。JSON として読めない場合は警告を出し、既定の設定で動作します（そのファイルは上書きしません）。

> **注意:** 設定ファイルにはコメント（`//` や `/* */`）を書けますが、保存時には残りません。
> トレイメニューで「有効」を切り替えたときや、辞書ファイルを選択したときに設定ファイル全体を書き直すため、
> それまでに書いたコメントは消えます（下の例のコメントは説明用です）。

```jsonc
{
  "dictionaryPath": null,          // 辞書ファイルのパス。null なら Duyin.exe のフォルダから自動検出
  "enabled": true,                 // Ctrl+C の検出を有効にするか（メニューの「有効」と連動）
  "trigger": "double",             // "double": Ctrl+C 2 回で表示、"single": 1 回で表示（メニューの「Ctrl+C 1 回で表示」と連動）
  "doublePressIntervalMs": 500,    // 2 回押しとみなす間隔（ミリ秒）
  "clipboardWaitMs": 600,          // 2 回目のコピーでクリップボードが更新されるのを待つ最大時間（ミリ秒）
  "maxInputLength": 2000,          // 変換する最大文字数
  "candidates": {                  // 候補が複数あるときの併記の書式
    "open": "（", "separator": "／", "close": "）"
  },
  "popup": {
    "fonts": ["Noto Sans TC", "Microsoft JhengHei UI"],  // 先頭から順にインストール済みのものを使用
    "fontSize": 14,
    "maxWidth": 560,               // 本文の最大幅（px）。超えると折り返し
    "maxHeight": 320,              // 本文の最大高さ（px）。超えるとスクロール
    "paddingHorizontal": 6,        // 左右の余白（100% 表示での px。表示倍率に合わせて拡大）
    "paddingVertical": 2,          // 上下の余白（同上）
    "syllableGap": 0.25,           // 音節の間のすき間（文字幅に対する比率。0 で詰め、1 で全角スペース。コピーには影響しない）
    "backColor": "#FFFFFF",
    "borderColor": "#919191",
    "showOriginal": true,          // 注音の上に元の漢字を小さく表示するか
    "originalFontSize": 9,
    "originalColor": "#919191",
    "showWordUnderline": true      // 辞書と一致した語の範囲を元の漢字の下に線で示すか
  },
  "toneColors": {                  // 声調ごとの色（#RRGGBB または色名）
    "first": "#B3251E", "second": "#006C35", "third": "#1157CE",
    "fourth": "#7438D2", "neutral": "#5E5E5E",
    "separator": "#919191",        // 複数候補の括弧・区切り
    "unknown": "#C7C7C7"           // 辞書に見つからなかった文字
  }
}
```

スタートアップ登録はレジストリで管理するため、設定ファイルには含みません。

## ビルド

.NET 10 SDK が必要です。

```
dotnet build Duyin.sln
dotnet test
```

`src/Duyin`（WinForms アプリ）は Windows でのみ実行できます（ビルドは `EnableWindowsTargeting` により他 OS でも可能）。
`src/Duyin.Core`（辞書読み込み・変換処理）は OS に依存しません。

実辞書を使ったテストを行う場合は、環境変数 `DUYIN_DICT` に辞書ファイルのパスを指定します。

```
DUYIN_DICT=path/to/dict_concised_2014_20260929.zip dotnet test
```

## 構成

| パス | 内容 |
|---|---|
| `src/Duyin.Core/XlsxSheetReader.cs` | 外部ライブラリなしの最小 xlsx リーダー |
| `src/Duyin.Core/ConcisedDictionaryLoader.cs` | 國語辭典簡編本データの読み込み |
| `src/Duyin.Core/ZhuyinConverter.cs` | 最長一致分割と注音への変換 |
| `src/Duyin.Core/ZhuyinTone.cs` | 声調の判定と色分け用の分割 |
| `src/Duyin.Core/DisplayBlock.cs` | ポップアップ表示用のブロック分割（元の漢字と注音の対応付け） |
| `src/Duyin/CopyDetector.cs` | 低レベルキーボードフックによる Ctrl+C（2 回押し・1 回）の検出 |
| `src/Duyin/TrayContext.cs` | タスクトレイ常駐・クリップボード読み取り |
| `src/Duyin/ResultPopup.cs` | 結果のポップアップ表示 |
| `src/Duyin/ZhuyinView.cs` | 声調で色分けした注音の描画（指定フォントで GDI 描画） |
| `src/Duyin/AppSettings.cs` | 設定ファイルの読み書き |

## 辞書の出典

中華民國教育部《國語辭典簡編本》
創用CC 姓名標示-禁止改作 3.0 臺灣 授權條款（CC BY-ND 3.0 TW）
