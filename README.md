# CodeDocs.CSharp

C# のソリューションやプロジェクトから、検索できる API リファレンスを生成する .NET CLI ツールです。
Roslyn と MSBuild が解決した型・メンバ・制約・参照関係に XML コメントを添えます。コメントのない API も宣言を掲載します。AI による説明の生成やメソッド本体の呼び出し解析は行いません。

**[公開サンプルを開く](https://github.oz-coden.com/codedocs-csharp/)** · [ソースコード](https://github.com/oz-coden/codedocs-csharp)

公開サンプルは CodeDocs.CSharp 自身の公開 API です。トップの `WorkspaceLoader.LoadAsync` で引数と戻り値を確認できます。メンバの **MD** で、所属型とメソッドの宣言・説明をまとめてコピーできます。

## 同梱サンプルを試す

.NET 10 SDK と Git があれば、ツールをインストールせずに試せます。次の例は Bash と PowerShell で実行できます。

```sh
git clone https://github.com/oz-coden/codedocs-csharp.git
cd codedocs-csharp
dotnet restore samples/Example/Example.csproj
dotnet run -c Release --project src/CodeDocs.Cli -- build samples/Example/Example.csproj --format html --format markdown --format json --single-file -o artifacts/example
```

| 目的 | 開くファイル |
| --- | --- |
| ブラウザで API を探す | `artifacts/example/html/index.html` |
| チャットやレビューで全文を共有する | `artifacts/example/markdown/api.md` |
| CLI・MCP・自作ツールから読む | `artifacts/example/json/api.json` |

HTML を開いて `/` を押し、`kind:method name:FindAsync` を検索します。候補を選んで `Enter` を押すと、[サンプルの宣言](https://github.com/oz-coden/codedocs-csharp/blob/main/samples/Example/Api.cs)と XML コメントを確認できます。ターミナルでも次のコマンドで、所属型とメソッドの説明をまとめて読めます。

```sh
dotnet run -c Release --no-build --project src/CodeDocs.Cli -- show artifacts/example 'Example.Repository<T>.FindAsync'
```

```text
Declaring type Example.Repository<T> // Stores values of T.
public async Task<(User? user, bool found)> FindAsync(int id) // Finds a user by ID.
```

## 自分のプロジェクトで使う

繰り返し使う場合は、クローンしたリポジトリのルートでローカルパッケージを作り、ユーザー単位でインストールします。

```sh
dotnet pack src/CodeDocs.Cli -c Release -o artifacts/packages
dotnet tool install --global CodeDocs.CSharp --add-source ./artifacts/packages --version $(dotnet msbuild src/CodeDocs.Cli/CodeDocs.Cli.csproj -getProperty:Version)
codedocs --version
```

既にインストール済みの場合は `dotnet tool install` を `dotnet tool update` に置き換えます。

対象のプロジェクトに移り、`MyApp.csproj` を実際のファイル名に置き換えます。`.sln` と `.slnx` も指定できます。MSBuild の評価やソースジェネレーターの実行を伴うため、信頼できるプロジェクトを使ってください。

```sh
dotnet restore MyApp.csproj
codedocs inspect MyApp.csproj --types-only
codedocs build MyApp.csproj -o docs/api
codedocs search docs/api 'kind:method documented:false' --limit 5
```

既定では公開 API の HTML を生成します。上の例では `docs/api/index.html` を開きます。**生成先は更新時にディレクトリごと置き換わる**ため、手書きの原稿は外に置いてください。

## ガイド

| やりたいこと | 読むページ |
| --- | --- |
| API を探す、参照元を見る、未記載の説明や差分を調べる | [CLI の使い方](https://github.com/oz-coden/codedocs-csharp/blob/main/docs/cli.md) |
| ブラウザで絞り込む、正規表現で検索する | [HTML の読み方と検索式](https://github.com/oz-coden/codedocs-csharp/blob/main/docs/html-reference.md) |
| 出力形式・可視性・解析エラー時の動作を設定する | [生成設定と終了コード](https://github.com/oz-coden/codedocs-csharp/blob/main/docs/configuration.md) |
| 生成物を手元の MCP クライアントにつなぐ | [読み取り専用 MCP](https://github.com/oz-coden/codedocs-csharp/blob/main/docs/mcp.md) |
| JSON をプログラムから読む | [JSON 契約とスキーマ](https://github.com/oz-coden/codedocs-csharp/blob/main/docs/json-contract.md) |
| SDK、C# 構文、XML コメントの扱いを確認する | [対応範囲](https://github.com/oz-coden/codedocs-csharp/blob/main/docs/support.md) · [制約](https://github.com/oz-coden/codedocs-csharp/blob/main/docs/limitations.md) |
| ビルドやテストを行う、公開サンプルを再生成する | [開発手順と設計](https://github.com/oz-coden/codedocs-csharp/blob/main/docs/architecture.md) |
