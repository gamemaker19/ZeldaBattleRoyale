// Checks every string in Tips.cs fits on one dialog page. Mirrors Dialog.Paginate and BitmapFont.WrapText, so keep it in step with them.
// Usage: node src/Engine/build/check_tips.js
const fs = require('fs');
const path = require('path');

const repoRoot = path.join(__dirname, '..', '..', '..');
const tipsPath = path.join(repoRoot, 'src', 'Engine', 'Royale2D', 'World', 'Tips.cs');
const font = JSON.parse(fs.readFileSync(path.join(repoRoot, 'assets', 'bitmap_fonts', 'menu.json'), 'utf8'));
const maxLineWidth = 176;
const maxLinesPerPage = 3;

const charWidth = c => (font.charMap[c] ?? font.charMap['?']).width + font.paddingX;
const textWidth = s => [...s].reduce((sum, c) => sum + charWidth(c), 0);

function wrapText(text) {
    const lines = [];
    const spaceWidth = charWidth(' ');
    let line = '';
    for (const paragraph of text.split('\n')) {
        let lineWidth = 0;
        for (const word of paragraph.split(' ')) {
            if (line.length > 0 && lineWidth + spaceWidth + textWidth(word) > maxLineWidth) {
                lines.push(line);
                line = '';
                lineWidth = 0;
            }
            if (line.length > 0) {
                line += ' ';
                lineWidth += spaceWidth;
            }
            for (const c of word) {
                if (line.length > 0 && lineWidth + charWidth(c) > maxLineWidth) {
                    lines.push(line);
                    line = '';
                    lineWidth = 0;
                }
                line += c;
                lineWidth += charWidth(c);
            }
        }
        lines.push(line);
        line = '';
    }
    return lines;
}

const source = fs.readFileSync(tipsPath, 'utf8');
const stringRegex = /"((?:[^"\\]|\\.)*)"/g;
let overflowCount = 0;
let match;
while ((match = stringRegex.exec(source))) {
    const lineNum = source.slice(0, match.index).split('\n').length;
    const text = match[1].replace(/\\n/g, '\n').replace(/\\"/g, '"').replace(/\\\\/g, '\\').trimEnd();
    const lines = wrapText(text);
    if (lines.length > maxLinesPerPage) {
        overflowCount++;
        console.log(`Tips.cs:${lineNum} wraps to ${lines.length} lines (max ${maxLinesPerPage}):\n  ${lines.join('\n  ')}`);
    }
}
console.log(overflowCount > 0 ? `${overflowCount} tip string(s) overflow one page` : 'All tip strings fit on one page');
process.exitCode = overflowCount > 0 ? 1 : 0;
