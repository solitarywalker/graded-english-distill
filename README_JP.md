# graded-english-distill

[English](README.md)

易しい英語だけで話すチャットのモデルを学習させるための会話を作り、そのモデルの作り方を置くリポジトリである。
使ってよい語は NGSL 1.2、CEFR-J Wordlist の B1 まで、名詞である。

## 会話の作り方

[llama.cpp](https://github.com/ggml-org/llama.cpp) の `llama-server` で、2つの LLM に話させる。

- **学習者の役**が先に話し、`prompts/topics.txt` の話題を持ち出す。そのあとは先生の発言に1〜2文の短い文で返す。
  `prompts/learner.txt`（易しい語しか知らない、日本に住む大人）に従う。発言ごとに、先生に返す（8割）、ほかの話をしたいと言う（1割）、
  自分の1日の話を始める（1割）のどれかになる。
- **先生**は `prompts/teacher.txt` をシステムプロンプトにして返す。頼むのは易しい英語と短い文だけで、
  返答の長さ・書き方・人柄などはモデルに任せる。変えるのは語彙だけにするためである。

先生の返答は、流れてくる間に1語ずつ確かめる。範囲外の語が出たら返答を戻し、そこから続きを書かせる（`RewindingGenerator`）。

1. ある節（最後の `. , ? ! : ;` のあとの部分）で1回目にだめなら、その語の手前まで戻す。
2. 2回目は、その節の頭まで戻す。
3. 3回目は、返答を捨て、種を変えて最初から作り直す。作り直した返答は、別の言い方になることが多いためである。

最初から作るのは3回までである。最後の回で3回目まで来たら、その語を残し、節の残りを確かめない。どの返答も終わるようにするためである。
残した語は `remainingWords` に記録し、学習ではその返答の手前で会話を打ち切る。

学習者が言った語は、先生の返答でも許す。学習者自身の言葉を言い換えさせると、会話が不自然になるためである。

語のチェック（`WordChecker`）が許すのは次の語である。

- NGSL 1.2 の見出し語と、載っている活用形
- CEFR-J の A1〜B1 の語。活用形は原形で照らし合わせる
- 名詞・固有名詞・間投詞。ただし `excluded_nouns.csv` の名詞（難しい動詞・形容詞・副詞と関連した名詞）は除く
- `country_adjectives.txt` の国・地域の形容詞（Chinese・Kenyan・English など）。大文字で始まる形のまま照らし合わせる
- `allowed_words.txt` の語（品詞の推定の誤りを直すもの）

品詞と原形は [Catalyst](https://github.com/curiosity-ai/catalyst) で推定する。太字の `**` は推定の前に空白にし、Catalyst が「その他」（X）とした語は、
大文字で始まれば固有名詞とみなす。Catalyst は、太字や箇条書きの頭の名前を読み誤るためである。

## 学習

システムプロンプトは会話を作るときだけに使う。学習には会話だけを使い、それまでの発言を入力に、先生の返答を答えにする。
こうして学習したモデルは、頼まれなくても範囲の中で話す。使う人が自分のシステムプロンプトを入れたときも同じである。

## 必要なもの

- .NET 10 SDK
- llama.cpp の `llama-server`
- GGUF の先生のモデルと学習者の役のモデル。今は、先生が Gemma 4 26B-A4B（`ggml-org/gemma-4-26B-A4B-it-GGUF` の Q4_0）、
  学習者の役が Gemma 4 E4B（`ggml-org/gemma-4-E4B-it-GGUF` の Q4_0）である。

## 使い方

語彙データを取得する（`vocabulary-files.txt` の SHA-256 と照らし合わせる）。

```sh
./fetch-vocabulary.sh
```

先生と学習者の役を起こす。16 GB の GPU なら、たとえば次のようにする。

```sh
llama-server -m gemma-4-26B-A4B-it-Q4_0.gguf -ngl 99 --n-cpu-moe 6 -c 36864 -np 3 --jinja --port 8090
llama-server -m gemma-4-E4B-it-Q4_0.gguf --device none -ngl 0 -c 49152 -np 3 --jinja --port 8091
```

会話を作る。

```sh
dotnet run --project src/GradedEnglish.Distill -- --teacher-url http://127.0.0.1:8090/ --learner-url http://127.0.0.1:8091/
```

| オプション | 既定 | 意味 |
| --- | --- | --- |
| `--teacher-url` | （必須） | 先生の `llama-server`。 |
| `--learner-url` | 先生と同じ | 学習者の役の `llama-server`。 |
| `--seed` | 1 | 最初の会話の種。*i* 番目（0から）の会話は種 + *i* を使う。 |
| `--count` | 話題の数 | 作る会話の数。*i* 番目の会話は *i* 番目の話題を使い、話題を一回りしたら頭に戻る。 |
| `--turns` | 20 | 1つの会話の学習者の発言の数。発言ごとに先生が返す。 |
| `--parallel` | 3 | 同時に作る会話の数。`llama-server` の `-np` に合わせる。 |
| `--output` | `out` | `<種>.json` を書く場所。もうある会話は飛ばす。 |
| `--teacher-prompt`・`--learner-prompt`・`--topics` | `prompts/…` | 指示文と話題。 |
| `--data` | `data` | `fetch-vocabulary.sh` が語彙データを置いた場所。 |

`<種>.json` には、種、話題、先生のシステムプロンプト、発言が入る。先生の発言には、`rejectedWords`（戻すもとになった語）、
`remainingWords`、`seconds`、`attempts`（最初から作った回数）も入る。`rejectedWords` はすべての回の分である。
学習者の発言には `kind`（`topic`・`answer`・`dont-know`・`change`・`own-topic`）が入る。

## テスト

```sh
dotnet test
```

テストは語彙データを読むので、先に `./fetch-vocabulary.sh` を流す。

## データとライセンス

コードは MIT ライセンスである（`LICENSE`）。

語彙データはこのリポジトリに入れていない。`fetch-vocabulary.sh` が、
[tell_vocabulary](https://github.com/solitarywalker/tell_vocabulary) のタグを付けた版から取得する。

- NGSL 1.2（Browne, C., Culligan, B., & Phillips, J.）：CC BY-SA 4.0。
- The CEFR-J Wordlist Version 1.5（東京外国語大学 投野由紀夫 編）：独自の条件。tell_vocabulary の README を参照。
- `excluded_nouns.csv` と `allowed_words.txt`：CC BY-SA 4.0。
- `country_adjectives.txt`：CC BY-SA 4.0。英語版 Wikipedia の記事「List of adjectival and demonymic forms for countries and nations」
  （版 1384750644、Wikipedia の寄稿者）の表から作ったもの。
- Catalyst とその英語モデル：MIT ライセンス。

## AI が生成したコード

このリポジトリのコード・スクリプト・指示文・README は [Claude Code](https://claude.com/claude-code) で書いた。
そうして書いたコミットには `Co-Authored-By: Claude` の行が付く。
