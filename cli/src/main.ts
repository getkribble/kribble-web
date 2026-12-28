import { runCommand } from './cli'

runCommand(process.argv.slice(2)).then(
  (exitCode) => (process.exitCode = exitCode),
  (error: Error) => {
    console.error(error.message)
    process.exitCode = 1
  },
)
