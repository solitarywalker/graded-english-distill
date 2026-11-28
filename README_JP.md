# graded-english-distill

[English](README.md)

易しい英語だけで話すチャットのモデルを学習させるための会話を作り、そのモデルの作り方を置くリポジトリである。
使ってよい語は NGSL 1.2、CEFR-J Wordlist の B1 まで、名詞である。語の一覧は [graded-english-vocabulary](https://github.com/solitarywalker/graded-english-vocabulary) にある。

## 会話の作り方

[llama.cpp](https://github.com/ggml-org/llama.cpp) の `llama-server` で、2つの LLM に話させる。

- **学習者の役**が先に話し、`prompts/topics-train.txt` の話題を持ち出す。そのあとは先生の発言に1〜2文の短い文で返す。
  `prompts/learner.txt`（英語を学んでいて、易しい語しか知らない大人）に従う。国・暮らし・先生との関係は決めない。
  どの使う人にも合う会話にするためである。
- **先生**は `prompts/teacher.txt` をシステムプロンプトにして返す。頼むのは易しい英語と短い文だけで、
  返答の長さ・書き方・人柄などはモデルに任せる。変えるのは語彙だけにするためである。

先生の返答は、流れてくる間に1語ずつ確かめる。範囲外の語が出たら返答を戻し、そこから続きを書かせる（`RewindingGenerator`）。

1. ある節（最後の `. , ? ! : ;` のあとの部分）で1回目にだめなら、その語の手前まで戻す。
2. 2回目は、その節の頭まで戻す。
3. 3回目は、返答を捨て、種を変えて最初から作り直す。作り直した返答は、別の言い方になることが多いためである。

最初から作るのは3回までである。最後の回で3回目まで来たら、その語を残し、節の残りを確かめない。どの返答も終わるようにするためである。
残した語は `remainingWords` に記録し、学習ではその返答の手前で会話を打ち切る。

学習者が言った語は、先生の返答でも許す。学習者自身の言葉を言い換えさせると、会話が不自然になるためである。

語のチェック（`WordChecker`）が許すのは次の語である。一覧はどれも graded-english-vocabulary にある。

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

手順は `training/` にある。16 GB の GPU で Gemma 4 E4B を LoRA で学習させ、LiteRT-LM の `.litertlm` に変換する。

```sh
cd training
./setup.sh                                  # 変換の venv（work/venv）。NixOS なら FHS 環境も建てる
./setup-train.sh                            # 学習の venv（work/train-venv）
./fetch.sh <公式の gemma-4-E4B-it.litertlm>  # 元の重みと、公式のモデルのメタデータ
./train.sh stage1 ../out                    # work/hf-stage1：prepare.py、train.py（LoRA）、merge.py
./convert.sh work/hf-stage1 work/out-stage1 # work/out-stage1/model.litertlm（約15分、スワップが要る）
```

- `prepare.py` は、会話ごとに、システムプロンプトのない1行の messages にする。範囲外の語が残った最初の返答（`remainingWords`）の手前で会話を打ち切る。
- `train.py` は、Unsloth で E4B を4ビットで読み込み、返答だけを学習させる。`merge.py` は、LoRA を量子化していない重みに混ぜる。
- `convert.sh` は、重みを量子化せずに書き出し、ai-edge-quantizer の `gemma4_mixed48_hr`（Hadamard 回転を使う4ビットの channelwise、
  層ごとの埋め込みは8ビット）で量子化し、公式のモデルと同じく活性を fp16 にする。

## 話題

| ファイル | 話題 | 使い道 |
| --- | --- | --- |
| `prompts/topics-train.txt` | 300。CEFR（4.2節）が載せる Threshold Level の14のテーマと、職業の領域に、20ずつ | 学習 |
| `prompts/topics-cefr-heldout.txt` | 30。同じ15分類から、さらに2つずつ | 学習したモデルを、CEFR のテーマの中の新しい話題で測る |
| `prompts/topics-ddc.txt` | 30。デューイ十進分類法の上位10分類から3つずつ | CEFR のテーマの外の話題で測る |

学習には CEFR のテーマだけを使い、取っておいた2つの組で、見たことのない話題でも易しい語で話せるかを、テーマの中と外に分けて見る。
どれだけ広く学習しても、こぼれる話題は多いためである。

## 測り方

モデルを測るときは、そのモデルを先生として `llama-server` で動かし、`--measure` を付ける。先生にはシステムプロンプトを渡さず、
返答は戻さずに一度で作り、範囲外の語は数えるだけにする（`remainingWords`）。元のモデルと学習したモデルを、取っておいた2つの組で流し、
`training/report.py` で比べる。

```sh
dotnet run --project src/GradedEnglish.Distill -- --teacher-url http://127.0.0.1:8090/ --learner-url http://127.0.0.1:8091/ \
  --measure --topics prompts/topics-ddc.txt --output measure/trained-ddc
python3 training/report.py measure/original-ddc measure/trained-ddc
```

`training/gguf.sh` は、Hugging Face の重みを Q4_0 の GGUF にする。llama.cpp の `convert_hf_to_gguf.py` を使う。
元のモデルと学習したモデルの両方をこれで変換し、量子化の形をそろえる（ggml-org の元のモデルの GGUF は、ほかのテンソルを Q8_0 で持つ）。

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
学習者の発言には `kind`（最初の発言は `topic`、そのあとは `reply`）が入る。

## テスト

```sh
dotnet test
```

テストは語彙データを読むので、先に `./fetch-vocabulary.sh` を流す。

## データとライセンス

コードは MIT ライセンスである（`LICENSE`）。

語彙データはこのリポジトリに入れていない。`fetch-vocabulary.sh` が、
[graded-english-vocabulary](https://github.com/solitarywalker/graded-english-vocabulary) のタグを付けた版から取得する。
`excluded_nouns.csv` と `country_adjectives.txt` を作るプログラムと元データも、そのリポジトリにある。

- NGSL 1.2（Browne, C., Culligan, B., & Phillips, J.）：CC BY-SA 4.0。
- The CEFR-J Wordlist Version 1.5（東京外国語大学 投野由紀夫 編）：独自の条件。graded-english-vocabulary の README を参照。
- `excluded_nouns.csv` と `allowed_words.txt`：CC BY-SA 4.0。
- `country_adjectives.txt`：CC BY-SA 4.0。英語版 Wikipedia の記事「List of adjectival and demonymic forms for countries and nations」
  （版 1384750644、Wikipedia の寄稿者）の表から作ったもの。
- Catalyst とその英語モデル：MIT ライセンス。

## AI が生成したコード

このリポジトリのコード・スクリプト・指示文・README は [Claude Code](https://claude.com/claude-code) で書いた。
そうして書いたコミットには `Co-Authored-By: Claude` の行が付く。
