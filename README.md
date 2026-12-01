# Duyin

選択した漢字の読みを注音符號（ㄅㄆㄇㄈ）で表示する、タスクトレイ常駐の Windows アプリです。

## 使い方

1. `Duyin.exe` を起動すると、タスクトレイに「注」アイコンが表示されます。
2. 任意のアプリで漢字を選択し、**Ctrl+C を 2 回すばやく**（500 ms 以内）押します。
3. マウスカーソルの近くに、注音だけの小さなポップアップが表示されます。
   - Esc、またはポップアップの外をクリックすると閉じます。
   - ポップアップ内の文字は選択してコピーできます（Ctrl+A で全選択）。

トレイアイコンの右クリックメニューで、一時的な無効化・Windows 起動時の自動実行（スタートアップ登録）・辞書ファイルの選択・終了ができます。
スタートアップ登録は `HKCU\Software\Microsoft\Windows\CurrentVersion\Run` に `Duyin` という値で登録します。

ポップアップのフォントは標楷體（DFKai-SB）です。インストールされていない場合は Microsoft JhengHei UI で表示します。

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

  色は `src/Duyin/ToneColors.cs` で変更できます。

## 辞書データの準備

辞書データはリポジトリに含めていません。以下からダウンロードしてください。

- 教育部 國語辭典簡編本 下載：
  https://language.moe.gov.tw/001/Upload/Files/site_content/M0001/respub/dict_concised_download.html
  （`dict_concised_2014_YYYYMMDD.zip`）

ダウンロードした zip（または中の xlsx）を次のいずれかに置くと自動で読み込みます。

- `Duyin.exe` と同じフォルダ、またはその下の `dict` フォルダ
- リポジトリの `dict` フォルダ（ビルド時に出力先へコピーされます）

見つからない場合は起動時にファイル選択ダイアログを表示します。選択したパスは
`%LOCALAPPDATA%\Duyin\dictionary-path.txt` に保存されます。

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
| `src/Duyin/DoubleCopyDetector.cs` | 低レベルキーボードフックによる Ctrl+C 2 回押しの検出 |
| `src/Duyin/TrayContext.cs` | タスクトレイ常駐・クリップボード読み取り |
| `src/Duyin/ResultPopup.cs` | 結果のポップアップ表示 |

## 辞書の出典

中華民國教育部《國語辭典簡編本》
創用CC 姓名標示-禁止改作 3.0 臺灣 授權條款（CC BY-ND 3.0 TW）
