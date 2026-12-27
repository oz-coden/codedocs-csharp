# SDK と解析範囲

[README](../README.md) · [生成設定](configuration.md) · [制約とトラブルシューティング](limitations.md)

## 実行環境

CodeDocs.CSharp のビルドには .NET 10 の安定版 SDK を使います。[global.json](../global.json) は 10.0.100 以上の 10.0 系からインストール済みの最新 feature band を選びます。ツールは `net10.0` を対象にしています。

解析対象は別のフレームワークでも構いません。対象の SDK、ワークロード、参照アセンブリを用意し、依存関係を `dotnet restore` で復元してください。MSBuild によるプロジェクト評価やソースジェネレーターの実行を伴うため、信頼できる入力に限って使用してください。

## 解析結果の契約

`.sln` と `.slnx` はソリューションとして、`.csproj` はプロジェクトとして読み込みます。MSBuildWorkspace が読み込んだ参照先プロジェクトも解析に含みます。言語バージョン、条件付きコンパイル、nullable などは対象プロジェクトの設定に従います。

| 対象 | 保持する情報 |
| --- | --- |
| 型 | class、struct、record、record struct、interface、enum、delegate、入れ子の型。列挙型の基底となる整数型 |
| メンバ | コンストラクタ、プライマリコンストラクタ、メソッド、プロパティ、インデクサ、フィールド、イベント、演算子、変換、明示的なインターフェイス実装 |
| 宣言 | 可視性、修飾子、アクセサ、`init`、`ref`・`in`・`out`、`params`、既定値、ジェネリック制約と変性 |
| 型の表現 | nullable、`dynamic`、名前付きタプル、配列、ポインタ、関数ポインタ、型引数 |
| 属性 | 型・メンバ、引数、戻り値、アクセサ、型パラメータ、アセンブリ・モジュールなどの属性。引数の型、配列、列挙値、`typeof` など |

`partial` 宣言は型ごとにまとめ、宣言ファイルと位置を保持します。ソースジェネレーターの出力や record の生成プロパティも、コンパイルに含まれる API として扱います。自動プロパティ、フィールド形式のイベント、record の位置パラメータ由来のプロパティでは、裏付けフィールドの属性を対応するメンバの `field:` 属性として扱います。裏付けフィールド自体はメンバ一覧に追加しません。

Roslyn 5.0 を使用し、C# 13 の回帰テストに加えて C# 14 の `field`、partial プロパティ・イベント、拡張ブロックを検証しています。拡張メンバは定義元の静的クラスからたどれます。拡張ブロックの型引数は `extensionTypeParameters`、レシーバーは `extensionReceiver` に保持し、メソッド自身の型引数や引数と区別します。コンパイラ内部のグループ化用の型や実装メソッドは一覧から除きます。

HTML、単一・複数ファイルの Markdown、JSON には共通の可視性設定を適用します。JSON での表現は [JSON 契約 v1](json-contract.md) を参照してください。

## XML コメントの書き方

一覧、検索、Markdown コピー、説明の記載率には `<summary>` を使います。呼び出し時に注意が必要な点は `<remarks>`、引数と戻り値は `<param>`、`<returns>` に書くと詳細で確認できます。メソッドの利用条件が型全体に共通する場合は、型の要約にも記載してください。

たとえば [同梱サンプル](../samples/Example/Api.cs)の `FindAsync` の直前には次のコメントがあります。

```csharp
/// <summary>Finds a user by ID.</summary>
/// <param name="id">The user ID.</param>
/// <returns>The user and whether it was found.</returns>
```

- 型パラメータには `<typeparam>`、プロパティの値には `<value>`、例外には `<exception>`、使用例には `<example>` を使えます。`<c>`、`<code>`、`<para>`、箇条書き・番号・表形式の `<list>` に対応します。
- `<see cref="User"/>` や `<seealso>` の参照先が掲載対象に含まれ、一意に特定できるときにリンクを生成します。
- `<inheritdoc/>` は明示した `cref`、オーバーライド元、基底型、インターフェイスの実装関係などから説明を引き継ぎます。例では `Repository<T>.Start` が `BaseService.Start` の説明を引き継ぎます。継承先の記述が優先され、引数や型パラメータの名前は個数が一致すると位置に従って対応付けられます。
- partial 宣言に複数の要約がある場合、空白のみの要約を除き、空白を正規化して同じ内容になるものを 1 回だけ掲載します。説明がなくても宣言を掲載し、本文から説明文を推測しません。

## 互換性検証

- [自己ドキュメントの検証](../.github/workflows/self-documentation.yml)では、Windows と Linux で同じ入力・構成・SDK・依存関係・ツール版を使って各 2 回生成し、環境ごとにバイト単位で比較します。異なる SDK や OS 間での同一性は保証しません。公開型・メンバの説明とリンク、インストールした CLI の応答とスキーマも検査します。
- [外部ライブラリの検証](../.github/workflows/interop.yml)では NetTopologySuite 2.6.0 の `netstandard2.1` を解析し、[利用例](../scripts/interop/Program.cs)と [Python の MCP クライアント](../scripts/interop/check_client.py)で動作を確認します。生成時間、ピーク RSS、出力サイズ、別プロセスでの記載率集計時間は実行ログに残ります。
- [Chrome](../.github/workflows/ci.yml) ではローカルファイル、[Firefox と Safari](../.github/workflows/readers.yml) ではループバック上の HTML で操作を検証します。Linux では検索欄の名前、件数、選択した宣言を Orca が読み上げるかも確認します。
