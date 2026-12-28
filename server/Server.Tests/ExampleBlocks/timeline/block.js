/** @type {import('@kribble/engine/blocks').MarkdownBlockDefinition} */
export default {
  kind: 'markdown',
  name: 'timeline',
  hasParts: true,
  snippet: 'timeline\n### ${1:Date}\n$0\n:::',

  check({ parts }) {
    return parts.length < 2 ? 'A timeline needs at least two dates.' : undefined
  },

  toHtml({ from, parts }, html) {
    const events = parts.map(({ heading, children }) => {
      const date = `<button type="button" class="timeline-date">${html.writeInlines(heading.children)}</button>`
      const content = `<div class="timeline-content">${html.writeNodes(children)}</div>`
      return `<li id="${html.createId(heading)}"${html.lineMark(heading.from)}>${date}${content}</li>`
    })
    return `<ul class="timeline"${html.lineMark(from)}>${events.join('')}</ul>`
  },

  toPrint({ parts }, print) {
    for (const { heading, children } of parts) {
      print.addTitled([{ text: '● ' }, ...print.getRuns(heading.children)], children, heading)
    }
  },
}
